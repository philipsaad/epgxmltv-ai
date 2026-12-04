using System.Diagnostics;
using EpgXmlAi.Infrastructure;
using Microsoft.Extensions.AI;

namespace EpgXmlAi.Llm;

public sealed class SharedRateGate
{
  private readonly TimeSpan _minInterval;
  private readonly SemaphoreSlim _gate = new(1, 1);
  private DateTimeOffset _lastCallUtc = DateTimeOffset.MinValue;

  public SharedRateGate(TimeSpan minInterval) => _minInterval = minInterval;

  public async Task WaitForSlotAsync(CancellationToken ct)
  {
    await _gate.WaitAsync(ct);
    try
    {
      var elapsed = DateTimeOffset.UtcNow - _lastCallUtc;
      if (elapsed < _minInterval)
        await Task.Delay(_minInterval - elapsed, ct);
      _lastCallUtc = DateTimeOffset.UtcNow;
    }
    finally
    {
      _gate.Release();
    }
  }
}

public sealed class ThrottlingChatClient : DelegatingChatClient
{
  private readonly string _modelId;
  private readonly bool _isPaidKey;
  private readonly SharedRateGate _rateGate;
  private readonly UsageTracker _usage;
  private readonly NewsroomTrace _trace;
  private readonly IChatClient? _fallbackClient;
  private readonly string? _fallbackModelId;
  private readonly bool _fallbackIsPaid;
  private readonly SharedRateGate? _fallbackRateGate;
  private readonly double _remainingPaidBudgetUsd;

  public ThrottlingChatClient(
      IChatClient inner,
      string modelId,
      bool isPaidKey,
      SharedRateGate rateGate,
      UsageTracker usage,
      NewsroomTrace trace,
      IChatClient? fallbackClient = null,
      string? fallbackModelId = null,
      bool fallbackIsPaid = false,
      SharedRateGate? fallbackRateGate = null,
      double remainingPaidBudgetUsd = double.PositiveInfinity)
      : base(inner)
  {
    _modelId = modelId;
    _isPaidKey = isPaidKey;
    _rateGate = rateGate;
    _usage = usage;
    _trace = trace;
    _fallbackClient = fallbackClient;
    _fallbackModelId = fallbackModelId;
    _fallbackIsPaid = fallbackIsPaid;
    _fallbackRateGate = fallbackRateGate;
    _remainingPaidBudgetUsd = remainingPaidBudgetUsd;
  }

  public override async Task<ChatResponse> GetResponseAsync(
      IEnumerable<ChatMessage> messages,
      ChatOptions? options = null,
      CancellationToken cancellationToken = default)
  {
    var messageList = messages as IList<ChatMessage> ?? messages.ToList();

    // Hard runtime budget cutoff: prevent Paid calls from breaching the $25.00 cap mid-run
    if (_isPaidKey && _usage.CurrentBilledUsd >= Math.Max(0.0, _remainingPaidBudgetUsd - 0.02))
    {
      if (_fallbackClient is not null && !string.IsNullOrWhiteSpace(_fallbackModelId) && !_fallbackIsPaid)
      {
        _trace.Warn($"Hard budget cap reached for {_modelId}; auto-downgrading call to Free {_fallbackModelId}.");
        if (_fallbackRateGate is not null)
          await _fallbackRateGate.WaitForSlotAsync(cancellationToken);
        var fbSw = Stopwatch.StartNew();
        var fbResp = await _fallbackClient.GetResponseAsync(messageList, options, cancellationToken);
        fbSw.Stop();
        RecordUsage(_fallbackModelId, false, fbResp, fbSw.ElapsedMilliseconds);
        return fbResp;
      }
      throw new InvalidOperationException($"Hard paid budget cutoff reached (${_usage.CurrentBilledUsd:F4} >= remaining ${_remainingPaidBudgetUsd:F4}).");
    }

    const int maxAttempts = 3;

    Exception? lastError = null;
    for (int attempt = 1; attempt <= maxAttempts; attempt++)
    {
      await _rateGate.WaitForSlotAsync(cancellationToken);
      var sw = Stopwatch.StartNew();
      try
      {
        var response = await base.GetResponseAsync(messageList, options, cancellationToken);
        sw.Stop();
        RecordUsage(_modelId, _isPaidKey, response, sw.ElapsedMilliseconds);
        return response;
      }
      catch (Exception ex) when (attempt < maxAttempts && IsTransient(ex))
      {
        lastError = ex;
        var delay = TimeSpan.FromSeconds(5 * attempt);
        var tierLabel = _isPaidKey ? "Paid" : "Free";
        _trace.Warn($"Gemini transient error on {_modelId} [{tierLabel}] ({Trim(ex.Message, 80)}); retrying in {delay.TotalSeconds:N0}s (attempt {attempt}/{maxAttempts})");
        await Task.Delay(delay, cancellationToken);
      }
      catch (Exception ex)
      {
        lastError = ex;
        break;
      }
    }

    // Model-tiering safety net: if the stronger tier model is unavailable/throttled, fall back cleanly
    if (_fallbackClient is not null && !string.IsNullOrWhiteSpace(_fallbackModelId))
    {
      _trace.Warn($"Model tier fallback: {_modelId} unavailable ({Trim(lastError?.Message ?? "error", 70)}); falling back to {_fallbackModelId} [{(_fallbackIsPaid ? "Paid" : "Free")}].");
      if (_fallbackRateGate is not null)
        await _fallbackRateGate.WaitForSlotAsync(cancellationToken);
      var sw = Stopwatch.StartNew();
      var fallbackResp = await _fallbackClient.GetResponseAsync(messageList, options, cancellationToken);
      sw.Stop();
      RecordUsage(_fallbackModelId, _fallbackIsPaid, fallbackResp, sw.ElapsedMilliseconds);
      return fallbackResp;
    }

    throw lastError ?? new InvalidOperationException($"Gemini call failed for {_modelId}.");
  }

  private void RecordUsage(string modelId, bool isPaidKey, ChatResponse response, long elapsedMs)
  {
    var input = response.Usage?.InputTokenCount ?? 0;
    var output = response.Usage?.OutputTokenCount ?? 0;
    var total = response.Usage?.TotalTokenCount ?? (input + output);
    // Include Gemini 4 internal reasoning/thinking tokens (part of Total - Input) in billed output tokens
    var billedOutput = Math.Max(output, Math.Max(0, total - input));
    _usage.RecordLlmCall(modelId, isPaidKey, input, billedOutput, total, elapsedMs);
  }

  private static bool IsTransient(Exception ex)
  {
    var msg = ex.ToString();
    if (msg.Contains("404", StringComparison.OrdinalIgnoreCase)
        || msg.Contains("400", StringComparison.OrdinalIgnoreCase)
        || msg.Contains("401", StringComparison.OrdinalIgnoreCase)
        || msg.Contains("403", StringComparison.OrdinalIgnoreCase)
        || msg.Contains("no longer available", StringComparison.OrdinalIgnoreCase))
      return false;

    return msg.Contains("429", StringComparison.OrdinalIgnoreCase)
        || msg.Contains("RESOURCE_EXHAUSTED", StringComparison.OrdinalIgnoreCase)
        || msg.Contains("503", StringComparison.OrdinalIgnoreCase)
        || msg.Contains("500", StringComparison.OrdinalIgnoreCase)
        || ex is HttpRequestException or TaskCanceledException;
  }

  private static string Trim(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}
