using System.Diagnostics;
using System.Text;
using EpgXmlAi.Agents;
using EpgXmlAi.Espn;
using EpgXmlAi.Infrastructure;
using EpgXmlAi.Leagues;
using EpgXmlAi.Llm;
using EpgXmlAi.Models;
using EpgXmlAi.Output;
using EpgXmlAi.Rag;
using EpgXmlAi.Tools;
using Microsoft.Extensions.AI;

namespace EpgXmlAi.Workflows;

public sealed record ComparisonPair(
    GameEntry Game,
    DeskTier Tier,
    string Angle,
    string Reason,
    string TemplateDescription,
    DescribedGame BaselineResult,
    DescribedGame? MidResult,
    DescribedGame PremiumResult);

public sealed record ModelComparisonResult(
    string LeagueName,
    string BaselineModel,
    bool BaselineIsPaid,
    string? MidModel,
    bool MidIsPaid,
    string PremiumModel,
    bool PremiumIsPaid,
    int TotalSlateGames,
    IReadOnlyList<ComparisonPair> Pairs,
    RunMetricsSummary TriageMetrics,
    RunMetricsSummary BaselineMetrics,
    RunMetricsSummary? MidMetrics,
    RunMetricsSummary PremiumMetrics,
    double BaselineDeskSeconds,
    double MidDeskSeconds,
    double PremiumDeskSeconds,
    double HybridThreeTierUsd,
    double HybridDeepOnlyUsd,
    LedgerSnapshot PrepaidLedger,
    string ReportPath,
    string PreviewHtmlPath);

public static class ModelComparisonRunner
{
  public static async Task<ModelComparisonResult> RunAsync(
      ILeagueProfile league,
      RunOptions options,
      EspnClient espn,
      GeminiServices gemini,
      EmbeddingCache embCache,
      SpendLedger ledger,
      NewsroomTrace trace,
      CancellationToken ct = default)
  {
    var baselineModel = options.GeminiModel;
    var midModel = !string.IsNullOrWhiteSpace(options.MidCompareModel)
        && !string.Equals(options.MidCompareModel, options.CompareModel, StringComparison.OrdinalIgnoreCase)
        ? options.MidCompareModel
        : null;
    var premiumModel = options.CompareModel!;

    var sharedUsage = new UsageTracker();
    sharedUsage.SetEmbeddingsUsePaidKey(gemini.EmbeddingsUsePaidKey);
    var indexer = new NewsIndexer(gemini.Embedder, embCache, options.EmbeddingModel, sharedUsage, trace);

    // Stage 1: Shared Ingest
    trace.Stage("1. Ingest (Shared)", $"Fetching live {league.DisplayName} scoreboard from ESPN");
    var now = DateTimeOffset.UtcNow;
    var games = await espn.FetchScheduleAsync(
        now.AddDays(-options.DaysBack),
        now.AddDays(options.DaysAhead),
        options.UrlOverride,
        ct);
    trace.Info($"Found {games.Count} {league.DisplayName} game(s) in schedule window.");

    // Stage 2: Shared RAG Index (Free key / cached embeddings)
    trace.Stage("2. Index (Shared)", "Fetching ESPN news & building RAG vector store once for apples-to-apples comparison");
    var teamIds = games.SelectMany(g => new[] { g.Home.Id, g.Away.Id });
    var articles = await espn.FetchNewsCorpusAsync(teamIds, ct);
    var vecIndex = await indexer.BuildIndexAsync(articles, ct);

    // Stage 3: Shared Producer Triage (Free key — locks identical Deep/Quick matchups for all tiers)
    trace.Stage("3. Shared Triage (Tier 1 Free)", $"Producer selecting identical Deep≤{options.DeepMax} & Quick≤{options.QuickMax} matchups for all tiers");
    var candidates = games.Select(g =>
    {
      var meta = league.DeriveGameMeta(g);
      var facts = league.BuildFactSheet(g, meta);
      var topIds = vecIndex.GetTopArticleIdsForTeams([g.Away.Id, g.Home.Id], limit: 3);
      var fp = DescriptionValidator.ComputeFingerprint(league.Key, $"{baselineModel}|{midModel}|{premiumModel}", facts, topIds);
      return (Game: g, Meta: meta, Fingerprint: fp);
    }).ToList();

    var producerTools = new ProducerTools(league, candidates, indexer, vecIndex, trace, options.DeepMax, options.QuickMax);
    using var triageClient = gemini.CreateScopedChatClient(baselineModel, preferPaidKey: false, sharedUsage, trace, out bool triageIsPaid);
    var producer = AgentFactory.CreateProducerAgent(triageClient, producerTools, baselineModel);

    try
    {
      using var _ = sharedUsage.Scope("Producer");
      trace.AgentTurn("Producer", $"Triaging {candidates.Count} game(s) [{baselineModel}, {(triageIsPaid ? "Paid" : "Free")}]");
      var session = await producer.CreateSessionAsync(ct);
      var resp = await producer.RunAsync(
          $"Triage today's {league.DisplayName} slate. Call get_slate and get_budget, optionally search_news on marquee matchups, and call assign_tier for every game.",
          session: session,
          cancellationToken: ct);
      if (!string.IsNullOrWhiteSpace(resp.Text))
        trace.AgentTurn("Producer", resp.Text.Trim());
    }
    catch (Exception ex)
    {
      trace.Warn($"Shared Producer failed ({ex.Message}); falling back to deterministic policy.");
    }

    var assignments = ResolveAssignments(candidates, producerTools.Assignments, options.DeepMax, options.QuickMax, trace);
    var llmTargets = assignments.Where(a => a.Tier is DeskTier.Deep or DeskTier.Quick).ToList();
    var triageMetrics = sharedUsage.BuildSummary();

    // Stage 4A: Tier 1 — Fast Free Baseline (gemini-3.5-flash-lite)
    var baselineUsage = new UsageTracker();
    var baselineIndexer = new NewsIndexer(gemini.Embedder, embCache, options.EmbeddingModel, baselineUsage, trace);
    using var baselineClient = gemini.CreateScopedChatClient(baselineModel, preferPaidKey: false, baselineUsage, trace, out bool baselineIsPaid);

    trace.Stage("4A. Tier 1 — Fast Free", $"{baselineModel} [{(baselineIsPaid ? "Paid" : "Free — $0.00")}] on {llmTargets.Count} matchup(s)");
    var baselineSw = Stopwatch.StartNew();
    var baselineResults = new Dictionary<string, DescribedGame>(StringComparer.Ordinal);
    foreach (var a in llmTargets)
    {
      baselineResults[a.Game.EventId] = await ExecuteDeskAsync(
          a, league, espn, baselineIndexer, vecIndex, baselineClient, baselineModel, baselineIsPaid, baselineUsage, trace, ct);
    }
    baselineSw.Stop();
    var baselineMetrics = baselineUsage.BuildSummary();

    // Stage 4B (Optional / Default on --compare): Tier 2 — Mid Paid (gemini-4-hydrogen)
    Dictionary<string, DescribedGame>? midResults = null;
    RunMetricsSummary? midMetrics = null;
    bool midIsPaid = false;
    double midSeconds = 0;

    if (!string.IsNullOrWhiteSpace(midModel))
    {
      var midUsage = new UsageTracker();
      var midIndexer = new NewsIndexer(gemini.Embedder, embCache, options.EmbeddingModel, midUsage, trace);
      using var midClient = gemini.CreateScopedChatClient(midModel, preferPaidKey: true, midUsage, trace, out midIsPaid);

      var midBanner = midIsPaid
          ? $"Paid Key — ${options.PrepaidBudgetUsd:F2} Prepaid Credit"
          : "WARNING: No GEMINI_PAID_API_KEY set; fell back to Free key";
      trace.Stage("4B. Tier 2 — Mid Paid", $"{midModel} [{midBanner}] on the exact same {llmTargets.Count} matchup(s)");

      var midSw = Stopwatch.StartNew();
      midResults = new Dictionary<string, DescribedGame>(StringComparer.Ordinal);
      foreach (var a in llmTargets)
      {
        midResults[a.Game.EventId] = await ExecuteDeskAsync(
            a, league, espn, midIndexer, vecIndex, midClient, midModel, midIsPaid, midUsage, trace, ct);
      }
      midSw.Stop();
      midSeconds = Math.Round(midSw.Elapsed.TotalSeconds, 1);
      midMetrics = midUsage.BuildSummary();
    }

    // Stage 4C: Tier 3 — Flagship Paid (gemini-4-neon)
    var premiumUsage = new UsageTracker();
    var premiumIndexer = new NewsIndexer(gemini.Embedder, embCache, options.EmbeddingModel, premiumUsage, trace);
    using var premiumClient = gemini.CreateScopedChatClient(premiumModel, preferPaidKey: true, premiumUsage, trace, out bool premiumIsPaid);

    var paidBanner = premiumIsPaid
        ? $"Paid Key — ${options.PrepaidBudgetUsd:F2} Prepaid Credit"
        : "WARNING: No GEMINI_PAID_API_KEY set; fell back to Free key";
    trace.Stage(midModel is not null ? "4C. Tier 3 — Flagship Paid" : "4B. Flagship Paid",
        $"{premiumModel} [{paidBanner}] on the exact same {llmTargets.Count} matchup(s)");

    var premiumSw = Stopwatch.StartNew();
    var premiumResults = new Dictionary<string, DescribedGame>(StringComparer.Ordinal);
    foreach (var a in llmTargets)
    {
      premiumResults[a.Game.EventId] = await ExecuteDeskAsync(
          a, league, espn, premiumIndexer, vecIndex, premiumClient, premiumModel, premiumIsPaid, premiumUsage, trace, ct);
    }
    premiumSw.Stop();

    var rawPremiumMetrics = premiumUsage.BuildSummary();
    double totalPaidThisRun = triageMetrics.ActualBilledUsd
        + baselineMetrics.ActualBilledUsd
        + (midMetrics?.ActualBilledUsd ?? 0.0)
        + rawPremiumMetrics.ActualBilledUsd;
    int totalPaidCalls = triageMetrics.PaidLlmCalls
        + baselineMetrics.PaidLlmCalls
        + (midMetrics?.PaidLlmCalls ?? 0)
        + rawPremiumMetrics.PaidLlmCalls;
    long totalPaidTokens = triageMetrics.PaidTotalTokens
        + baselineMetrics.PaidTotalTokens
        + (midMetrics?.PaidTotalTokens ?? 0)
        + rawPremiumMetrics.PaidTotalTokens;

    var modelsLabel = midModel is not null
        ? $"{baselineModel} (Free) vs {midModel} (Mid Paid) vs {premiumModel} (Flagship Paid)"
        : $"{baselineModel} (Free) vs {premiumModel} (Paid)";

    var ledgerSnap = await ledger.RecordRunAsync(
        league.Key,
        "model-comparison",
        modelsLabel,
        totalPaidCalls,
        totalPaidTokens,
        totalPaidThisRun,
        ct);

    var premiumMetrics = premiumUsage.BuildSummary(ledgerSnap);

    // Projections:
    // 1. Hybrid Deep-Only: Free Producer + Free QuickDesk + Paid Flagship DeepDesk
    double deepOnlyNeonUsd = premiumMetrics.ByAgent
        .Where(a => a.Agent is "Researcher" or "DeepWriter")
        .Sum(a => a.PaygEquivalentUsd);

    // 2. 3-Tier Hybrid: Free Producer + Paid Mid QuickDesk (Hydrogen) + Paid Flagship DeepDesk (Neon)
    double midQuickUsd = midMetrics?.ByAgent
        .Where(a => a.Agent == "QuickWriter")
        .Sum(a => a.PaygEquivalentUsd) ?? 0.0;
    double hybridThreeTierUsd = deepOnlyNeonUsd + midQuickUsd;

    var pairs = llmTargets
        .OrderBy(a => a.Tier == DeskTier.Deep ? 0 : 1)
        .ThenBy(a => a.Game.StartUtc)
        .Select(a => new ComparisonPair(
            a.Game,
            a.Tier,
            a.Angle,
            a.Reason,
            league.BuildTemplateDescription(a.Game, a.Meta),
            baselineResults[a.Game.EventId],
            midResults?.GetValueOrDefault(a.Game.EventId),
            premiumResults[a.Game.EventId]))
        .ToList();

    var reportPath = $"output/{league.Key}-model-comparison.md";
    var previewPath = $"output/{league.Key}-comparison-epg.html";
    var result = new ModelComparisonResult(
        LeagueName: league.DisplayName,
        BaselineModel: baselineModel,
        BaselineIsPaid: baselineIsPaid,
        MidModel: midModel,
        MidIsPaid: midIsPaid,
        PremiumModel: premiumModel,
        PremiumIsPaid: premiumIsPaid,
        TotalSlateGames: games.Count,
        Pairs: pairs,
        TriageMetrics: triageMetrics,
        BaselineMetrics: baselineMetrics,
        MidMetrics: midMetrics,
        PremiumMetrics: premiumMetrics,
        BaselineDeskSeconds: Math.Round(baselineSw.Elapsed.TotalSeconds, 1),
        MidDeskSeconds: midSeconds,
        PremiumDeskSeconds: Math.Round(premiumSw.Elapsed.TotalSeconds, 1),
        HybridThreeTierUsd: hybridThreeTierUsd,
        HybridDeepOnlyUsd: deepOnlyNeonUsd,
        PrepaidLedger: ledgerSnap,
        ReportPath: reportPath,
        PreviewHtmlPath: previewPath);

    await ComparisonReportWriter.WriteAsync(result, options, ct);
    await EpgPreviewWriter.WriteComparisonPreviewAsync(league, result, previewPath, ct);
    return result;
  }

  private static async Task<DescribedGame> ExecuteDeskAsync(
      GameAssignment a,
      ILeagueProfile league,
      EspnClient espn,
      NewsIndexer indexer,
      VectorIndex vecIndex,
      IChatClient chatClient,
      string modelId,
      bool isPaidKey,
      UsageTracker usage,
      NewsroomTrace trace,
      CancellationToken ct)
  {
    var templateDesc = league.BuildTemplateDescription(a.Game, a.Meta);
    var factSheet = league.BuildFactSheet(a.Game, a.Meta);
    var tierTag = isPaidKey ? "Paid" : "Free";

    if (a.Tier == DeskTier.Deep)
    {
      var researchTools = new ResearchTools(espn, indexer, vecIndex, trace, $"Researcher/{modelId}");
      var researcher = AgentFactory.CreateResearcherAgent(chatClient, researchTools, modelId);

      string brief = "";
      try
      {
        using var _ = usage.Scope("Researcher");
        trace.AgentTurn($"Researcher [{modelId}/{tierTag}]", $"Investigating {a.Game.MatchupLabel}");
        var rSession = await researcher.CreateSessionAsync(ct);
        var rResp = await researcher.RunAsync(
            $"Prepare a Research Brief for this game.\nProducer angle: {a.Angle}\nEventId: {a.Game.EventId}\n\nFacts:\n{factSheet}",
            session: rSession,
            cancellationToken: ct);
        brief = rResp.Text?.Trim() ?? "";
        trace.Info($"Research Brief ready ({brief.Length} chars, {researchTools.VerifiedPeople.Count} roster/injury name(s) verified).");
      }
      catch (Exception ex)
      {
        trace.Warn($"Researcher [{modelId}] failed: {ex.Message}");
      }

      var writerLoop = AgentFactory.CreateDeepWriterWithEditorLoop(
          chatClient, a.Game, researchTools.VerifiedPeople, trace, out var getIterations, modelId);

      try
      {
        using var _ = usage.Scope("DeepWriter");
        trace.AgentTurn($"DeepWriter+Editor [{modelId}/{tierTag}]", $"Drafting & reviewing copy for {a.Game.MatchupLabel}");
        var prompt = new StringBuilder();
        prompt.AppendLine($"Producer editorial angle: {a.Angle}");
        prompt.AppendLine();
        prompt.AppendLine("Official Game Facts:");
        prompt.AppendLine(factSheet);
        if (!string.IsNullOrWhiteSpace(brief))
        {
          prompt.AppendLine();
          prompt.AppendLine("Verified Research Brief:");
          prompt.AppendLine(brief);
        }

        var wSession = await writerLoop.CreateSessionAsync(ct);
        var wResp = await writerLoop.RunAsync(prompt.ToString(), session: wSession, cancellationToken: ct);
        var check = DescriptionValidator.Validate(wResp.Text, a.Game, researchTools.VerifiedPeople);
        if (check.IsValid)
        {
          return new DescribedGame(
              a.Game, DeskTier.Deep, check.CleanedText, templateDesc, a.Reason,
              researchTools.ToolsUsed, getIterations(), FellBackToTemplate: false, ModelUsed: modelId, UsedPaidKey: isPaidKey);
        }
        trace.Warn($"DeepWriter [{modelId}] rejected ({string.Join("; ", check.Issues)}); falling back to template.");
      }
      catch (Exception ex)
      {
        trace.Warn($"DeepWriter+Editor [{modelId}] failed: {ex.Message}; falling back to template.");
      }

      return new DescribedGame(
          a.Game, DeskTier.Deep, templateDesc, templateDesc, a.Reason,
          researchTools.ToolsUsed, getIterations(), FellBackToTemplate: true, ModelUsed: $"{modelId} (fallback)", UsedPaidKey: isPaidKey);
    }

    // QuickDesk
    var quickWriter = AgentFactory.CreateQuickWriterAgent(chatClient, indexer, vecIndex, a.Game, trace, modelId);
    try
    {
      using var _ = usage.Scope("QuickWriter");
      trace.AgentTurn($"QuickWriter [{modelId}/{tierTag}]", $"Drafting copy for {a.Game.MatchupLabel}");
      var qSession = await quickWriter.CreateSessionAsync(ct);
      var qResp = await quickWriter.RunAsync($"Angle: {a.Angle}\n\nFacts:\n{factSheet}", session: qSession, cancellationToken: ct);
      var verifiedPeople = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      try
      {
        var awayRoster = await espn.FetchRosterAsync(a.Game.Away.Id, ct);
        var homeRoster = await espn.FetchRosterAsync(a.Game.Home.Id, ct);
        foreach (var p in awayRoster) verifiedPeople.Add(p.Name);
        foreach (var p in homeRoster) verifiedPeople.Add(p.Name);
      }
      catch
      {
        // If roster fetch fails, fall back to format-only validation
      }
      var check = DescriptionValidator.Validate(qResp.Text, a.Game, verifiedPeople);
      if (check.IsValid)
      {
        trace.Info($"Validator passed ({check.CleanedText.Length} chars).");
        return new DescribedGame(
            a.Game, DeskTier.Quick, check.CleanedText, templateDesc, a.Reason,
            ["TextSearchProvider(AutoRAG)"], 1, FellBackToTemplate: false, ModelUsed: modelId, UsedPaidKey: isPaidKey);
      }
      trace.Warn($"QuickWriter [{modelId}] rejected ({string.Join("; ", check.Issues)}); falling back to template.");
    }
    catch (Exception ex)
    {
      trace.Warn($"QuickWriter [{modelId}] failed: {ex.Message}; falling back to template.");
    }

    return new DescribedGame(
        a.Game, DeskTier.Quick, templateDesc, templateDesc, a.Reason,
        ["TextSearchProvider(AutoRAG)"], 1, FellBackToTemplate: true, ModelUsed: $"{modelId} (fallback)", UsedPaidKey: isPaidKey);
  }

  private static List<GameAssignment> ResolveAssignments(
      IReadOnlyList<(GameEntry Game, GameMeta Meta, string Fingerprint)> candidates,
      IReadOnlyDictionary<string, GameAssignment> assigned,
      int deepMax,
      int quickMax,
      NewsroomTrace trace)
  {
    int deepLeft = deepMax - assigned.Values.Count(a => a.Tier == DeskTier.Deep);
    int quickLeft = quickMax - assigned.Values.Count(a => a.Tier == DeskTier.Quick);
    var list = new List<GameAssignment>();

    foreach (var (game, meta, fp) in candidates)
    {
      if (assigned.TryGetValue(game.EventId, out var a))
      {
        list.Add(a);
        continue;
      }

      DeskTier fallback = DeskTier.Template;
      string reason = "Policy guard fallback";
      if (deepLeft > 0 && (meta.IsPlayoff || meta.IsMarquee))
      {
        fallback = DeskTier.Deep;
        deepLeft--;
        reason = "Policy guard fallback (marquee)";
      }
      else if (quickLeft > 0)
      {
        fallback = DeskTier.Quick;
        quickLeft--;
        reason = "Policy guard fallback (Quick budget)";
      }
      var gAssign = new GameAssignment(game, meta, fallback, "Highlight key matchup stakes.", reason, fp);
      list.Add(gAssign);
      trace.Decision(gAssign);
    }

    return list;
  }
}
