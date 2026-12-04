using System.Diagnostics;

namespace EpgXmlAi.Llm;

public sealed record LlmCallRecord(
    string Agent,
    string Model,
    bool IsPaidKey,
    long InputTokens,
    long OutputTokens,
    long TotalTokens,
    long DurationMs);

public sealed record AgentUsageSummary(
    string Agent,
    string Model,
    bool IsPaidKey,
    int Calls,
    long InputTokens,
    long OutputTokens,
    long TotalTokens,
    double ActualBilledUsd,
    double PaygEquivalentUsd);

public sealed record RunMetricsSummary(
    IReadOnlyList<AgentUsageSummary> ByAgent,
    int TotalLlmCalls,
    int PaidLlmCalls,
    long TotalInputTokens,
    long TotalOutputTokens,
    long TotalTokens,
    long PaidTotalTokens,
    int EmbeddingCalls,
    bool EmbeddingsUsePaidKey,
    int EmbeddingCacheHits,
    int NewEmbeddings,
    long EstimatedEmbeddingTokens,
    int ArticlesFetched,
    int ChunksIndexed,
    long TotalCorpusChars,
    long RagRetrievedChars,
    int RagQueries,
    int MemoryHits,
    int MemorySaved,
    int ActiveCachedDescriptions,
    double ActualBilledUsd,
    double PaygEquivalentUsd,
    double ElapsedSeconds,
    LedgerSnapshot? PrepaidLedger = null)
{
  public long FullCorpusEstTokensPerQuery => TotalCorpusChars / 4;
  public long AvgRetrievedEstTokensPerQuery => RagQueries > 0 ? (RagRetrievedChars / 4) / RagQueries : 0;

  public double RagTokenReductionPercent
  {
    get
    {
      if (RagQueries == 0 || TotalCorpusChars == 0) return 0;
      double fullTotal = (double)TotalCorpusChars * RagQueries;
      double saved = Math.Max(0, fullTotal - RagRetrievedChars);
      return Math.Round((saved / fullTotal) * 100.0, 1);
    }
  }
}

public sealed class UsageTracker
{
  private sealed class ScopeCell
  {
    public LlmCallRecord? LastCall;
  }

  private static readonly AsyncLocal<string?> CurrentAgent = new();
  private static readonly AsyncLocal<ScopeCell?> CurrentScopeCell = new();

  private readonly Lock _gate = new();
  private readonly Stopwatch _runClock = Stopwatch.StartNew();
  private readonly List<LlmCallRecord> _calls = [];

  private int _embeddingCalls;
  private bool _embeddingsUsePaidKey;
  private int _embeddingCacheHits;
  private int _newEmbeddings;
  private long _estimatedEmbeddingTokens;
  private int _articlesFetched;
  private int _chunksIndexed;
  private long _totalCorpusChars;
  private long _ragRetrievedChars;
  private int _ragQueries;
  private int _memoryHits;
  private int _memorySaved;
  private int _activeCachedDescriptions;

  public IDisposable Scope(string agentName)
  {
    var previousAgent = CurrentAgent.Value;
    var previousCell = CurrentScopeCell.Value;
    CurrentAgent.Value = agentName;
    CurrentScopeCell.Value = new ScopeCell();
    return new ScopeHandle(previousAgent, previousCell);
  }

  public string ActiveAgent => CurrentAgent.Value ?? "General";
  public LlmCallRecord? LastScopedCall => CurrentScopeCell.Value?.LastCall;

  public double CurrentBilledUsd
  {
    get
    {
      lock (_gate)
      {
        double chat = 0.0;
        foreach (var c in _calls)
        {
          if (c.IsPaidKey)
            chat += EstimateChatCostUsd(c.Model, c.InputTokens, c.OutputTokens);
        }
        double emb = _embeddingsUsePaidKey ? (_estimatedEmbeddingTokens / 1_000_000.0) * 0.15 : 0.0;
        return chat + emb;
      }
    }
  }

  public void SetEmbeddingsUsePaidKey(bool isPaid)
  {
    lock (_gate) _embeddingsUsePaidKey = isPaid;
  }

  public void RecordLlmCall(
      string model,
      bool isPaidKey,
      long inputTokens,
      long outputTokens,
      long totalTokens,
      long durationMs)
  {
    var agent = ActiveAgent;
    var total = totalTokens > 0 ? totalTokens : inputTokens + outputTokens;
    var record = new LlmCallRecord(agent, model, isPaidKey, inputTokens, outputTokens, total, durationMs);
    if (CurrentScopeCell.Value is { } cell)
      cell.LastCall = record;
    lock (_gate)
    {
      _calls.Add(record);
    }
  }

  public void RecordIndexing(int articles, int chunks, long corpusChars, int cacheHits, int newEmbeddings, int embeddingCalls, long embeddedChars)
  {
    lock (_gate)
    {
      _articlesFetched = articles;
      _chunksIndexed = chunks;
      _totalCorpusChars = corpusChars;
      _embeddingCacheHits += cacheHits;
      _newEmbeddings += newEmbeddings;
      _embeddingCalls += embeddingCalls;
      _estimatedEmbeddingTokens += embeddedChars / 4;
    }
  }

  public void RecordRagQuery(long retrievedChars, bool embeddedQuery, long queryChars)
  {
    lock (_gate)
    {
      _ragQueries++;
      _ragRetrievedChars += retrievedChars;
      if (embeddedQuery)
      {
        _embeddingCalls++;
        _estimatedEmbeddingTokens += Math.Max(1, queryChars / 4);
      }
    }
  }

  public void RecordMemoryHit()
  {
    lock (_gate) _memoryHits++;
  }

  public void RecordMemorySaved()
  {
    lock (_gate) _memorySaved++;
  }

  public void SetActiveCachedDescriptions(int count)
  {
    lock (_gate) _activeCachedDescriptions = count;
  }

  public RunMetricsSummary BuildSummary(LedgerSnapshot? ledger = null)
  {
    lock (_gate)
    {
      var byAgent = _calls
          .GroupBy(c => (c.Agent, c.Model, c.IsPaidKey))
          .Select(g =>
          {
            var inp = g.Sum(x => x.InputTokens);
            var outp = g.Sum(x => x.OutputTokens);
            var tot = g.Sum(x => x.TotalTokens);
            var payg = EstimateChatCostUsd(g.Key.Model, inp, outp);
            var billed = g.Key.IsPaidKey ? payg : 0.0;
            return new AgentUsageSummary(
                      g.Key.Agent,
                      g.Key.Model,
                      g.Key.IsPaidKey,
                      g.Count(),
                      inp,
                      outp,
                      tot,
                      billed,
                      payg);
          })
          .OrderBy(a => AgentSortOrder(a.Agent))
          .ThenBy(a => a.Agent, StringComparer.Ordinal)
          .ToList();

      double paygChatUsd = byAgent.Sum(a => a.PaygEquivalentUsd);
      double billedChatUsd = byAgent.Sum(a => a.ActualBilledUsd);
      double embPaygUsd = (_estimatedEmbeddingTokens / 1_000_000.0) * 0.15;
      double embBilledUsd = _embeddingsUsePaidKey ? embPaygUsd : 0.0;

      return new RunMetricsSummary(
          ByAgent: byAgent,
          TotalLlmCalls: _calls.Count,
          PaidLlmCalls: _calls.Count(c => c.IsPaidKey),
          TotalInputTokens: _calls.Sum(c => c.InputTokens),
          TotalOutputTokens: _calls.Sum(c => c.OutputTokens),
          TotalTokens: _calls.Sum(c => c.TotalTokens),
          PaidTotalTokens: _calls.Where(c => c.IsPaidKey).Sum(c => c.TotalTokens),
          EmbeddingCalls: _embeddingCalls,
          EmbeddingsUsePaidKey: _embeddingsUsePaidKey,
          EmbeddingCacheHits: _embeddingCacheHits,
          NewEmbeddings: _newEmbeddings,
          EstimatedEmbeddingTokens: _estimatedEmbeddingTokens,
          ArticlesFetched: _articlesFetched,
          ChunksIndexed: _chunksIndexed,
          TotalCorpusChars: _totalCorpusChars,
          RagRetrievedChars: _ragRetrievedChars,
          RagQueries: _ragQueries,
          MemoryHits: _memoryHits,
          MemorySaved: _memorySaved,
          ActiveCachedDescriptions: _activeCachedDescriptions,
          ActualBilledUsd: billedChatUsd + embBilledUsd,
          PaygEquivalentUsd: paygChatUsd + embPaygUsd,
          ElapsedSeconds: Math.Round(_runClock.Elapsed.TotalSeconds, 1),
          PrepaidLedger: ledger);
    }
  }

  /// <summary>
  /// 2026 Gemini API pay-as-you-go pricing (USD per 1M input / output tokens).
  /// Used to compute exact billed spend on paid-project calls and equivalent unit economics on free-tier calls.
  /// </summary>
  public static (double InputPer1M, double OutputPer1M) GetModelRatesPer1M(string model)
  {
    var m = model.ToLowerInvariant();
    if (m.Contains("3.1-flash-lite")) return (0.25, 1.50);
    if (m.Contains("flash-lite") || m.Contains("lite")) return (0.30, 2.50);
    if (m.Contains("3.8-flash") || m.Contains("3.7-flash") || m.Contains("3.6-flash")) return (0.75, 3.75);
    if (m.Contains("4-hydrogen")) return (1.50, 7.50);
    if (m.Contains("3.5-flash") || m.Contains("flash")) return (1.50, 9.00);
    if (m.Contains("4-carbon") || m.Contains("4-argon")) return (4.00, 20.00);
    if (m.Contains("4-neon")) return (3.00, 15.00);
    if (m.Contains("pro")) return (2.00, 12.00);
    return (1.50, 9.00);
  }

  public static double EstimateChatCostUsd(string model, long inputTokens, long outputTokens)
  {
    var (inPer1M, outPer1M) = GetModelRatesPer1M(model);
    return (inputTokens / 1_000_000.0) * inPer1M + (outputTokens / 1_000_000.0) * outPer1M;
  }

  private static int AgentSortOrder(string agent) => agent switch
  {
    "Producer" => 0,
    "Researcher" => 1,
    "DeepWriter" => 2,
    "QuickWriter" => 3,
    _ => 9
  };

  private sealed class ScopeHandle(string? previousAgent, ScopeCell? previousCell) : IDisposable
  {
    public void Dispose()
    {
      CurrentAgent.Value = previousAgent;
      CurrentScopeCell.Value = previousCell;
    }
  }
}
