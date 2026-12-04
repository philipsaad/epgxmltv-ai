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
using Microsoft.Agents.AI.Workflows;

namespace EpgXmlAi.Workflows;

public sealed record NewsroomContext(
    ILeagueProfile League,
    RunOptions Options,
    EspnClient Espn,
    NewsIndexer Indexer,
    DescriptionCache DescCache,
    GeminiServices? Gemini,
    UsageTracker Usage,
    SpendLedger Ledger,
    NewsroomTrace Trace);

public sealed record IngestedSlate(IReadOnlyList<GameEntry> Games);

public sealed record IndexedSlate(IReadOnlyList<GameEntry> Games, VectorIndex Index);

public sealed record NewsroomRunResult(
    IReadOnlyList<DescribedGame> Games,
    IReadOnlyDictionary<DeskTier, int> CountsByTier,
    long XmlBytes,
    string XmlPath,
    string GzPath,
    string ReportPath,
    string PreviewHtmlPath,
    string MermaidGraph,
    RunMetricsSummary Metrics);

public static class NewsroomWorkflow
{
  public static Workflow Build(NewsroomContext ctx, out Func<string> getMermaid)
  {
    string mermaid = "";
    getMermaid = () => mermaid;

    var ingest = ((Func<RunOptions, IWorkflowContext, CancellationToken, ValueTask<IngestedSlate>>)(
        async (opts, _, ct) =>
        {
          ctx.Trace.Stage("1. Ingest", $"Fetching live {ctx.League.DisplayName} scoreboard from ESPN");
          var now = DateTimeOffset.UtcNow;
          var games = await ctx.Espn.FetchScheduleAsync(
                  now.AddDays(-opts.DaysBack),
                  now.AddDays(opts.DaysAhead),
                  opts.UrlOverride,
                  ct);
          ctx.Trace.Info($"Found {games.Count} {ctx.League.DisplayName} game(s) in schedule window.");
          return new IngestedSlate(games);
        })).BindAsExecutor("Ingest");

    var index = ((Func<IngestedSlate, IWorkflowContext, CancellationToken, ValueTask<IndexedSlate>>)(
        async (slate, _, ct) =>
        {
          ctx.Trace.Stage("2. Index", "Fetching ESPN news & building RAG vector store (with embedding cache)");
          var teamIds = slate.Games.SelectMany(g => new[] { g.Home.Id, g.Away.Id });
          var articles = await ctx.Espn.FetchNewsCorpusAsync(teamIds, ct);
          var vecIndex = await ctx.Indexer.BuildIndexAsync(articles, ct);
          return new IndexedSlate(slate.Games, vecIndex);
        })).BindAsExecutor("Index");

    var orchestrator = new OrchestratorExecutor(ctx).BindExecutor();
    var deepDesk = new DeepDeskExecutor(ctx).BindExecutor();
    var quickDesk = new QuickDeskExecutor(ctx).BindExecutor();
    var reuseDesk = new ReuseDeskExecutor(ctx).BindExecutor();
    var templateDesk = new TemplateDeskExecutor(ctx).BindExecutor();
    var assembler = new AssemblerExecutor(ctx, () => mermaid).BindExecutor();

    var workflow = new WorkflowBuilder(ingest)
        .WithName("EpgNewsroomWorkflow")
        .WithDescription("Agentic EPG newsroom: Ingest -> RAG Index -> Producer Orchestrator -> Deep/Quick/Reuse/Template Desks -> Assembler")
        .AddEdge(ingest, index)
        .AddEdge(index, orchestrator)
        .AddEdge<GameAssignment>(orchestrator, deepDesk, a => a?.Tier == DeskTier.Deep, "Tier=Deep")
        .AddEdge<GameAssignment>(orchestrator, quickDesk, a => a?.Tier == DeskTier.Quick, "Tier=Quick")
        .AddEdge<GameAssignment>(orchestrator, reuseDesk, a => a?.Tier == DeskTier.Reuse, "Tier=Reuse")
        .AddEdge<GameAssignment>(orchestrator, templateDesk, a => a?.Tier == DeskTier.Template, "Tier=Template")
        .AddEdge<PlanSummary>(orchestrator, assembler, _ => true, "PlanSummary")
        .AddEdge(deepDesk, assembler)
        .AddEdge(quickDesk, assembler)
        .AddEdge(reuseDesk, assembler)
        .AddEdge(templateDesk, assembler)
        .WithOutputFrom(assembler)
        .Build();

    mermaid = WorkflowVisualizer.ToMermaidString(workflow);
    return workflow;
  }

  private sealed class OrchestratorExecutor(NewsroomContext ctx) : Executor<IndexedSlate>("Orchestrator")
  {
    protected override ProtocolBuilder ConfigureProtocol(ProtocolBuilder protocolBuilder) => base
        .ConfigureProtocol(protocolBuilder)
        .SendsMessage<PlanSummary>()
        .SendsMessage<GameAssignment>();

    public override async ValueTask HandleAsync(IndexedSlate slate, IWorkflowContext wfCtx, CancellationToken ct)
    {
      ctx.Trace.Stage("3. Orchestrator", "Long-Term Memory Check + Policy Guard + Producer Agent Triage");
      await ctx.DescCache.LoadAsync(ct);

      const string modelKey = "facts-v2";
      var finalAssignments = new List<GameAssignment>();
      var candidates = new List<(GameEntry Game, GameMeta Meta, string Fingerprint)>();

      // 1. Pre-policy guard (deterministic): long-term memory cache hits -> Reuse; no AI -> Template
      foreach (var game in slate.Games)
      {
        var meta = ctx.League.DeriveGameMeta(game);
        var facts = ctx.League.BuildFactSheet(game, meta);
        var topNewsIds = slate.Index.GetTopArticleIdsForTeams([game.Away.Id, game.Home.Id], limit: 3);
        var fp = DescriptionValidator.ComputeFingerprint(ctx.League.Key, modelKey, facts, topNewsIds);

        if (!ctx.Options.IgnoreCache && ctx.DescCache.TryGet(game.EventId, fp, out var cachedDesc))
        {
          ctx.Usage.RecordMemoryHit();
          var reuse = new GameAssignment(game, meta, DeskTier.Reuse, "", "Long-term memory hit (unchanged fingerprint)", fp, cachedDesc);
          finalAssignments.Add(reuse);
          ctx.Trace.Decision(reuse);
          continue;
        }

        if (ctx.Options.NoAi || ctx.Gemini is null)
        {
          var tpl = new GameAssignment(game, meta, DeskTier.Template, "", "Deterministic mode (--no-ai / no key)", fp);
          finalAssignments.Add(tpl);
          ctx.Trace.Decision(tpl);
          continue;
        }

        candidates.Add((game, meta, fp));
      }

      // 2. Producer Agent (Fast model tier) triages remaining games via typed tool calls
      if (candidates.Count > 0 && ctx.Gemini is not null)
      {
        var producerTools = new ProducerTools(
            ctx.League,
            candidates,
            ctx.Indexer,
            slate.Index,
            ctx.Trace,
            ctx.Options.DeepMax,
            ctx.Options.QuickMax);

        var producer = AgentFactory.CreateProducerAgent(ctx.Gemini.FastChatClient, producerTools, ctx.Gemini.FastModel);
        var producerTier = ctx.Gemini.FastUsesPaidKey ? "Paid" : "Free";
        ctx.Trace.AgentTurn("Producer", $"Evaluating {candidates.Count} game(s) with budget Deep≤{ctx.Options.DeepMax}, Quick≤{ctx.Options.QuickMax} [model: {ctx.Gemini.FastModel} ({producerTier})]");

        try
        {
          using var _ = ctx.Usage.Scope("Producer");
          var session = await producer.CreateSessionAsync(ct);
          var response = await producer.RunAsync(
              $"Triage today's {ctx.League.DisplayName} slate. Call get_slate and get_budget, optionally search_news on marquee matchups, and call assign_tier for every game.",
              session: session,
              cancellationToken: ct);
          if (!string.IsNullOrWhiteSpace(response.Text))
            ctx.Trace.AgentTurn("Producer", response.Text.Trim());
        }
        catch (Exception ex)
        {
          ctx.Trace.Warn($"Producer agent failed ({ex.Message}); falling back to deterministic policy for unassigned games.");
        }

        // 3. Post-policy guard (deterministic): enforce hard budget caps & ensure every candidate is assigned
        int deepLeft = ctx.Options.DeepMax - producerTools.Assignments.Values.Count(a => a.Tier == DeskTier.Deep);
        int quickLeft = ctx.Options.QuickMax - producerTools.Assignments.Values.Count(a => a.Tier == DeskTier.Quick);

        foreach (var (game, meta, fp) in candidates)
        {
          if (producerTools.Assignments.TryGetValue(game.EventId, out var assigned))
          {
            finalAssignments.Add(assigned);
            continue;
          }

          DeskTier fallbackTier = DeskTier.Template;
          string reason = "Policy guard fallback (unassigned by Producer)";
          if (deepLeft > 0 && (meta.IsPlayoff || meta.IsMarquee))
          {
            fallbackTier = DeskTier.Deep;
            deepLeft--;
            reason = "Policy guard fallback (marquee game)";
          }
          else if (quickLeft > 0)
          {
            fallbackTier = DeskTier.Quick;
            quickLeft--;
            reason = "Policy guard fallback (within Quick budget)";
          }

          var guardAssign = new GameAssignment(game, meta, fallbackTier, "Highlight key matchup stakes.", reason, fp);
          finalAssignments.Add(guardAssign);
          ctx.Trace.Decision(guardAssign);
        }
      }

      // Share the RAG index in a shared workflow state scope so all desks can retrieve from it
      await wfCtx.QueueStateUpdateAsync("vector_index", slate.Index, scopeName: "newsroom", ct);

      // Emit PlanSummary to Assembler, then route each GameAssignment to its desk
      var counts = Enum.GetValues<DeskTier>().ToDictionary(t => t, t => finalAssignments.Count(a => a.Tier == t));
      await wfCtx.SendMessageAsync(new PlanSummary(finalAssignments.Count, counts), ct);

      foreach (var assignment in finalAssignments)
      {
        await wfCtx.SendMessageAsync(assignment, ct);
      }
    }
  }

  private sealed class DeepDeskExecutor(NewsroomContext ctx) : Executor<GameAssignment, DescribedGame>("DeepDesk")
  {
    public override async ValueTask<DescribedGame> HandleAsync(GameAssignment a, IWorkflowContext wfCtx, CancellationToken ct)
    {
      var deepModel = ctx.Gemini?.DeepModel ?? "none";
      bool deepPaid = ctx.Gemini?.DeepUsesPaidKey ?? false;
      var deepTierLabel = deepPaid ? $"Paid — ${ctx.Options.PrepaidBudgetUsd:F2} prepaid credit" : "Free";
      ctx.Trace.Stage("4. DeepDesk", $"{a.Game.MatchupLabel} — Researcher → DeepWriter + Editor Loop [{deepModel} ({deepTierLabel})]");
      var templateDesc = ctx.League.BuildTemplateDescription(a.Game, a.Meta);
      if (ctx.Gemini is null)
        return new DescribedGame(a.Game, DeskTier.Deep, templateDesc, templateDesc, a.Reason, [], 0, FellBackToTemplate: true, ModelUsed: "template");

      var vecIndex = await wfCtx.ReadStateAsync<VectorIndex>("vector_index", scopeName: "newsroom", ct) ?? new VectorIndex();
      var researchTools = new ResearchTools(ctx.Espn, ctx.Indexer, vecIndex, ctx.Trace, "Researcher");
      var researcher = AgentFactory.CreateResearcherAgent(ctx.Gemini.DeepChatClient, researchTools, deepModel);

      string factSheet = ctx.League.BuildFactSheet(a.Game, a.Meta);
      string brief = "";
      try
      {
        using var _ = ctx.Usage.Scope("Researcher");
        ctx.Trace.AgentTurn("Researcher", $"Investigating {a.Game.MatchupLabel}");
        var rSession = await researcher.CreateSessionAsync(ct);
        var rResp = await researcher.RunAsync(
            $"Prepare a Research Brief for this game.\nProducer angle: {a.Angle}\nEventId: {a.Game.EventId}\n\nFacts:\n{factSheet}",
            session: rSession,
            cancellationToken: ct);
        brief = rResp.Text?.Trim() ?? "";
        ctx.Trace.Info($"Research Brief ready ({brief.Length} chars, {researchTools.VerifiedPeople.Count} roster/injury name(s) verified).");
      }
      catch (Exception ex)
      {
        ctx.Trace.Warn($"Researcher failed for {a.Game.MatchupLabel}: {ex.Message}");
      }

      // Writer wrapped in LoopAgent with Editor evaluator (up to 3 iterations)
      var writerLoop = AgentFactory.CreateDeepWriterWithEditorLoop(
          ctx.Gemini.DeepChatClient,
          a.Game,
          researchTools.VerifiedPeople,
          ctx.Trace,
          out var getIterations,
          deepModel);

      try
      {
        using var _ = ctx.Usage.Scope("DeepWriter");
        ctx.Trace.AgentTurn("DeepWriter+Editor", $"Drafting & reviewing copy for {a.Game.MatchupLabel}");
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
          var lastCall = ctx.Usage.LastScopedCall;
          var actualModel = lastCall?.Model ?? deepModel;
          var actualPaid = lastCall?.IsPaidKey ?? deepPaid;
          ctx.DescCache.Set(a.Game.EventId, a.Fingerprint, actualModel, DeskTier.Deep, check.CleanedText);
          ctx.Usage.RecordMemorySaved();
          return new DescribedGame(
              a.Game, DeskTier.Deep, check.CleanedText, templateDesc, a.Reason,
              researchTools.ToolsUsed, getIterations(), FellBackToTemplate: false, ModelUsed: actualModel, UsedPaidKey: actualPaid);
        }

        ctx.Trace.Warn($"DeepWriter exhausted retries ({string.Join("; ", check.Issues)}); falling back to template.");
      }
      catch (Exception ex)
      {
        ctx.Trace.Warn($"DeepWriter+Editor failed for {a.Game.MatchupLabel}: {ex.Message}; falling back to template.");
      }

      return new DescribedGame(
          a.Game, DeskTier.Deep, templateDesc, templateDesc, a.Reason,
          researchTools.ToolsUsed, getIterations(), FellBackToTemplate: true, ModelUsed: "template (fallback)");
    }
  }

  private sealed class QuickDeskExecutor(NewsroomContext ctx) : Executor<GameAssignment, DescribedGame>("QuickDesk")
  {
    public override async ValueTask<DescribedGame> HandleAsync(GameAssignment a, IWorkflowContext wfCtx, CancellationToken ct)
    {
      var quickModel = ctx.Gemini?.QuickModel ?? "none";
      bool quickPaid = ctx.Gemini?.QuickUsesPaidKey ?? false;
      var quickTierLabel = quickPaid ? $"Paid — ${ctx.Options.PrepaidBudgetUsd:F2} prepaid credit" : "Free";
      ctx.Trace.Stage("4. QuickDesk", $"{a.Game.MatchupLabel} — QuickWriter + Auto-RAG [{quickModel} ({quickTierLabel})]");
      var templateDesc = ctx.League.BuildTemplateDescription(a.Game, a.Meta);
      if (ctx.Gemini is null)
        return new DescribedGame(a.Game, DeskTier.Quick, templateDesc, templateDesc, a.Reason, [], 0, FellBackToTemplate: true, ModelUsed: "template");

      var vecIndex = await wfCtx.ReadStateAsync<VectorIndex>("vector_index", scopeName: "newsroom", ct) ?? new VectorIndex();
      var quickWriter = AgentFactory.CreateQuickWriterAgent(ctx.Gemini.QuickChatClient, ctx.Indexer, vecIndex, a.Game, ctx.Trace, quickModel);
      var factSheet = ctx.League.BuildFactSheet(a.Game, a.Meta);

      try
      {
        using var _ = ctx.Usage.Scope("QuickWriter");
        ctx.Trace.AgentTurn("QuickWriter", $"Drafting copy for {a.Game.MatchupLabel}");
        var session = await quickWriter.CreateSessionAsync(ct);
        var resp = await quickWriter.RunAsync(
            $"Angle: {a.Angle}\n\nFacts:\n{factSheet}",
            session: session,
            cancellationToken: ct);

        var verifiedPeople = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
          var awayRoster = await ctx.Espn.FetchRosterAsync(a.Game.Away.Id, ct);
          var homeRoster = await ctx.Espn.FetchRosterAsync(a.Game.Home.Id, ct);
          foreach (var p in awayRoster) verifiedPeople.Add(p.Name);
          foreach (var p in homeRoster) verifiedPeople.Add(p.Name);
        }
        catch
        {
          // If roster fetch fails, fall back to format-only validation
        }

        var check = DescriptionValidator.Validate(resp.Text, a.Game, verifiedPeople);
        if (check.IsValid)
        {
          var lastCall = ctx.Usage.LastScopedCall;
          var actualModel = lastCall?.Model ?? quickModel;
          var actualPaid = lastCall?.IsPaidKey ?? quickPaid;
          ctx.DescCache.Set(a.Game.EventId, a.Fingerprint, actualModel, DeskTier.Quick, check.CleanedText);
          ctx.Usage.RecordMemorySaved();
          ctx.Trace.Info($"Validator passed ({check.CleanedText.Length} chars) — saved to long-term memory.");
          return new DescribedGame(
              a.Game, DeskTier.Quick, check.CleanedText, templateDesc, a.Reason,
              ["TextSearchProvider(AutoRAG)"], 1, FellBackToTemplate: false, ModelUsed: actualModel, UsedPaidKey: actualPaid);
        }

        ctx.Trace.Warn($"QuickWriter output rejected ({string.Join("; ", check.Issues)}); falling back to template.");
      }
      catch (Exception ex)
      {
        ctx.Trace.Warn($"QuickWriter failed for {a.Game.MatchupLabel}: {ex.Message}; falling back to template.");
      }

      return new DescribedGame(
          a.Game, DeskTier.Quick, templateDesc, templateDesc, a.Reason,
          ["TextSearchProvider(AutoRAG)"], 1, FellBackToTemplate: true, ModelUsed: "template (fallback)");
    }
  }

  private sealed class ReuseDeskExecutor(NewsroomContext ctx) : Executor<GameAssignment, DescribedGame>("ReuseDesk")
  {
    public override ValueTask<DescribedGame> HandleAsync(GameAssignment a, IWorkflowContext wfCtx, CancellationToken ct)
    {
      var templateDesc = ctx.League.BuildTemplateDescription(a.Game, a.Meta);
      var desc = !string.IsNullOrWhiteSpace(a.CachedDescription) ? a.CachedDescription : templateDesc;
      return ValueTask.FromResult(new DescribedGame(
          a.Game, DeskTier.Reuse, desc, templateDesc, a.Reason, ["memory-cache"], 0, FellBackToTemplate: false, ModelUsed: "memory (0 tokens)"));
    }
  }

  private sealed class TemplateDeskExecutor(NewsroomContext ctx) : Executor<GameAssignment, DescribedGame>("TemplateDesk")
  {
    public override ValueTask<DescribedGame> HandleAsync(GameAssignment a, IWorkflowContext wfCtx, CancellationToken ct)
    {
      var templateDesc = ctx.League.BuildTemplateDescription(a.Game, a.Meta);
      return ValueTask.FromResult(new DescribedGame(
          a.Game, DeskTier.Template, templateDesc, templateDesc, a.Reason, [], 0, FellBackToTemplate: false, ModelUsed: "template (0 tokens)"));
    }
  }

  private sealed class AssemblerExecutor : Executor
  {
    private readonly NewsroomContext _ctx;
    private readonly Func<string> _getMermaid;
    private PlanSummary? _plan;
    private readonly List<DescribedGame> _collected = [];

    public AssemblerExecutor(NewsroomContext ctx, Func<string> getMermaid) : base("Assembler")
    {
      _ctx = ctx;
      _getMermaid = getMermaid;
    }

    protected override ProtocolBuilder ConfigureProtocol(ProtocolBuilder protocolBuilder) => protocolBuilder
        .ConfigureRoutes(r => r
            .AddHandler<PlanSummary>(OnPlanAsync)
            .AddHandler<DescribedGame>(OnDescribedGameAsync))
        .YieldsOutput<NewsroomRunResult>();

    private async ValueTask OnPlanAsync(PlanSummary plan, IWorkflowContext wfCtx, CancellationToken ct)
    {
      _plan = plan;
      await TryFinalizeAsync(wfCtx, ct);
    }

    private async ValueTask OnDescribedGameAsync(DescribedGame item, IWorkflowContext wfCtx, CancellationToken ct)
    {
      _collected.Add(item);
      await TryFinalizeAsync(wfCtx, ct);
    }

    private async ValueTask TryFinalizeAsync(IWorkflowContext wfCtx, CancellationToken ct)
    {
      if (_plan is null || _collected.Count < _plan.TotalGames) return;

      _ctx.Trace.Stage("5. Assembler", $"Writing structured XMLTV, saving memory & generating report for {_collected.Count} game(s)");
      var ordered = _collected.OrderBy(g => g.Game.StartUtc).ToList();

      var programmes = ordered
          .SelectMany(g =>
          {
            var meta = _ctx.League.DeriveGameMeta(g.Game);
            return _ctx.League.DeriveProgrammePair(g.Game, meta, g.FinalDescription);
          })
          .ToList();

      var outPath = _ctx.Options.OutputPath ?? _ctx.League.DefaultOutputPath;
      var (rawBytes, xmlPath, gzPath) = await XmltvWriter.WriteAsync(_ctx.League, programmes, outPath, ct);
      var activeCached = await _ctx.DescCache.SaveForActiveEventsAsync(ordered.Select(g => g.Game.EventId), ct);
      _ctx.Usage.SetActiveCachedDescriptions(activeCached);

      var rawMetrics = _ctx.Usage.BuildSummary();
      var ledgerSnap = rawMetrics.PaidLlmCalls > 0 || rawMetrics.ActualBilledUsd > 0
          ? await _ctx.Ledger.RecordRunAsync(
              _ctx.League.Key,
              _ctx.Gemini?.IsModelTiered == true ? "hybrid-tiered" : "paid-run",
              $"Triage={_ctx.Options.GeminiModel}, Quick={_ctx.Options.EffectiveQuickModel}, Deep={_ctx.Options.EffectiveDeepModel}",
              rawMetrics.PaidLlmCalls,
              rawMetrics.PaidTotalTokens,
              rawMetrics.ActualBilledUsd,
              ct)
          : await _ctx.Ledger.LoadSnapshotAsync(ct);

      var metrics = _ctx.Usage.BuildSummary(ledgerSnap);
      var mermaid = _getMermaid();
      var reportPath = _ctx.League.DefaultReportPath;
      await ReportWriter.WriteAsync(_ctx.League, _ctx.Options, ordered, _plan.CountsByTier, metrics, mermaid, reportPath, ct);

      var previewPath = $"output/{_ctx.League.Key}-epg-preview.html";
      await EpgPreviewWriter.WriteRunPreviewAsync(_ctx.League, ordered, metrics, previewPath, ct);

      await wfCtx.YieldOutputAsync(
          new NewsroomRunResult(ordered, _plan.CountsByTier, rawBytes, xmlPath, gzPath, reportPath, previewPath, mermaid, metrics),
          ct);
    }
  }
}
