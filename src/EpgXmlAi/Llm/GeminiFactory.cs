using EpgXmlAi.Infrastructure;
using EpgXmlAi.Models;
using Google.GenAI;
using Microsoft.Extensions.AI;

namespace EpgXmlAi.Llm;

public sealed class GeminiServices : IDisposable
{
  private readonly Client? _freeRawClient;
  private readonly Client? _paidRawClient;
  private readonly SharedRateGate _freeRateGate;
  private readonly SharedRateGate _paidRateGate;
  private readonly bool _ownsSeparateQuickClient;
  private readonly bool _ownsSeparateDeepClient;

  public IChatClient FastChatClient { get; }
  public IChatClient QuickChatClient { get; }
  public IChatClient DeepChatClient { get; }
  public string FastModel { get; }
  public string QuickModel { get; }
  public string DeepModel { get; }
  public bool FastUsesPaidKey { get; }
  public bool QuickUsesPaidKey { get; }
  public bool DeepUsesPaidKey { get; }
  public bool EmbeddingsUsePaidKey { get; }
  public bool HasFreeKey => _freeRawClient is not null;
  public bool HasPaidKey => _paidRawClient is not null;
  public bool IsModelTiered =>
      !string.Equals(FastModel, QuickModel, StringComparison.OrdinalIgnoreCase)
      || !string.Equals(FastModel, DeepModel, StringComparison.OrdinalIgnoreCase)
      || FastUsesPaidKey != QuickUsesPaidKey
      || FastUsesPaidKey != DeepUsesPaidKey;
  public IEmbeddingGenerator<string, Embedding<float>> Embedder { get; }
  public UsageTracker Usage { get; }

  private GeminiServices(
      Client? freeRawClient,
      Client? paidRawClient,
      SharedRateGate freeRateGate,
      SharedRateGate paidRateGate,
      IChatClient fastChatClient,
      IChatClient quickChatClient,
      IChatClient deepChatClient,
      bool ownsSeparateQuickClient,
      bool ownsSeparateDeepClient,
      string fastModel,
      string quickModel,
      string deepModel,
      bool fastUsesPaidKey,
      bool quickUsesPaidKey,
      bool deepUsesPaidKey,
      bool embeddingsUsePaidKey,
      IEmbeddingGenerator<string, Embedding<float>> embedder,
      UsageTracker usage)
  {
    _freeRawClient = freeRawClient;
    _paidRawClient = paidRawClient;
    _freeRateGate = freeRateGate;
    _paidRateGate = paidRateGate;
    FastChatClient = fastChatClient;
    QuickChatClient = quickChatClient;
    DeepChatClient = deepChatClient;
    _ownsSeparateQuickClient = ownsSeparateQuickClient;
    _ownsSeparateDeepClient = ownsSeparateDeepClient;
    FastModel = fastModel;
    QuickModel = quickModel;
    DeepModel = deepModel;
    FastUsesPaidKey = fastUsesPaidKey;
    QuickUsesPaidKey = quickUsesPaidKey;
    DeepUsesPaidKey = deepUsesPaidKey;
    EmbeddingsUsePaidKey = embeddingsUsePaidKey;
    Embedder = embedder;
    Usage = usage;
  }

  public static GeminiServices Create(
      string? freeApiKey,
      string? paidApiKey,
      RunOptions options,
      UsageTracker usage,
      NewsroomTrace trace,
      double remainingPaidBudgetUsd = double.PositiveInfinity)
  {
    var freeClient = !string.IsNullOrWhiteSpace(freeApiKey) ? new Client(apiKey: freeApiKey) : null;
    var paidClient = !string.IsNullOrWhiteSpace(paidApiKey) ? new Client(apiKey: paidApiKey) : null;

    if (freeClient is null && paidClient is null)
      throw new InvalidOperationException("At least one Gemini API key (GEMINI_API_KEY or GEMINI_PAID_API_KEY) is required.");

    var freeGate = new SharedRateGate(TimeSpan.FromMilliseconds(Math.Max(0, options.MinCallIntervalMs)));
    var paidGate = new SharedRateGate(TimeSpan.FromMilliseconds(Math.Min(400, Math.Max(0, options.MinCallIntervalMs))));

    var fastModel = options.GeminiModel;
    var quickModel = options.EffectiveQuickModel;
    var deepModel = options.EffectiveDeepModel;

    // Tier 1 (Fast Free): drives Producer triage & embeddings ($0.00) unless --use-paid or only paid key exists
    bool fastUsesPaid = (options.UsePaidForAll && paidClient is not null) || freeClient is null;
    var fastRaw = fastUsesPaid ? paidClient! : freeClient!;
    var fastGate = fastUsesPaid ? paidGate : freeGate;

    var baseFast = fastRaw.AsIChatClient(fastModel);
    var fastThrottled = new ThrottlingChatClient(baseFast, fastModel, fastUsesPaid, fastGate, usage, trace, remainingPaidBudgetUsd: remainingPaidBudgetUsd);
    var fastChat = fastThrottled
        .AsBuilder()
        .UseFunctionInvocation()
        .Build();

    // Tier 2 (Mid Paid): QuickDesk — only uses Paid key when --use-paid, no free key, or quickModel is explicitly a paid-tier model
    bool quickDiffers = !string.Equals(fastModel, quickModel, StringComparison.OrdinalIgnoreCase);
    bool quickUsesPaid = paidClient is not null && (options.UsePaidForAll || freeClient is null || (quickDiffers && IsPaidTierModel(quickModel)));
    bool separateQuick = quickDiffers || (quickUsesPaid != fastUsesPaid);
    IChatClient quickChat = fastChat;
    if (separateQuick)
    {
      var quickRaw = quickUsesPaid ? paidClient! : freeClient!;
      var quickGate = quickUsesPaid ? paidGate : freeGate;
      var baseQuick = quickRaw.AsIChatClient(quickModel);
      var quickThrottled = new ThrottlingChatClient(
          baseQuick,
          quickModel,
          quickUsesPaid,
          quickGate,
          usage,
          trace,
          fallbackClient: baseFast,
          fallbackModelId: fastModel,
          fallbackIsPaid: fastUsesPaid,
          fallbackRateGate: fastGate,
          remainingPaidBudgetUsd: remainingPaidBudgetUsd);
      quickChat = quickThrottled
          .AsBuilder()
          .UseFunctionInvocation()
          .Build();
    }

    // Tier 3 (Flagship Paid): DeepDesk — only uses Paid key when --use-paid, no free key, or deepModel is explicitly a paid-tier model
    bool deepDiffers = !string.Equals(fastModel, deepModel, StringComparison.OrdinalIgnoreCase);
    bool deepUsesPaid = paidClient is not null && (options.UsePaidForAll || freeClient is null || (deepDiffers && IsPaidTierModel(deepModel)));
    bool separateDeep = deepDiffers || (deepUsesPaid != fastUsesPaid);
    IChatClient deepChat = fastChat;
    if (separateDeep)
    {
      var deepRaw = deepUsesPaid ? paidClient! : freeClient!;
      var deepGate = deepUsesPaid ? paidGate : freeGate;
      var baseDeep = deepRaw.AsIChatClient(deepModel);
      var deepThrottled = new ThrottlingChatClient(
          baseDeep,
          deepModel,
          deepUsesPaid,
          deepGate,
          usage,
          trace,
          fallbackClient: baseFast,
          fallbackModelId: fastModel,
          fallbackIsPaid: fastUsesPaid,
          fallbackRateGate: fastGate,
          remainingPaidBudgetUsd: remainingPaidBudgetUsd);
      deepChat = deepThrottled
          .AsBuilder()
          .UseFunctionInvocation()
          .Build();
    }

    bool embUsesPaid = (options.UsePaidForAll && paidClient is not null) || freeClient is null;
    var embRaw = embUsesPaid ? paidClient! : freeClient!;
    usage.SetEmbeddingsUsePaidKey(embUsesPaid);
    var embedder = embRaw.AsIEmbeddingGenerator(options.EmbeddingModel, defaultModelDimensions: 768);

    return new GeminiServices(
        freeClient,
        paidClient,
        freeGate,
        paidGate,
        fastChat,
        quickChat,
        deepChat,
        separateQuick,
        separateDeep,
        fastModel,
        quickModel,
        deepModel,
        fastUsesPaid,
        quickUsesPaid,
        deepUsesPaid,
        embUsesPaid,
        embedder,
        usage);
  }

  public IChatClient CreateScopedChatClient(
      string modelId,
      bool preferPaidKey,
      UsageTracker scopedTracker,
      NewsroomTrace trace,
      out bool actualIsPaid)
  {
    actualIsPaid = preferPaidKey ? _paidRawClient is not null : _freeRawClient is null;
    var raw = actualIsPaid ? _paidRawClient! : _freeRawClient!;
    var gate = actualIsPaid ? _paidRateGate : _freeRateGate;

    var baseClient = raw.AsIChatClient(modelId);
    var throttled = new ThrottlingChatClient(baseClient, modelId, actualIsPaid, gate, scopedTracker, trace);
    return throttled
        .AsBuilder()
        .UseFunctionInvocation()
        .Build();
  }

  private static bool IsPaidTierModel(string model)
  {
    var m = model.ToLowerInvariant();
    if (m.Contains("flash-lite") || m.Contains("lite")) return false;
    return m.Contains("gemini-4") || m.Contains("pro") || m.Contains("3.8-flash") || m.Contains("3.7-flash");
  }

  public void Dispose()
  {
    if (_ownsSeparateDeepClient)
      DeepChatClient.Dispose();
    if (_ownsSeparateQuickClient)
      QuickChatClient.Dispose();
    FastChatClient.Dispose();
    Embedder.Dispose();
    _freeRawClient?.Dispose();
    _paidRawClient?.Dispose();
  }
}
