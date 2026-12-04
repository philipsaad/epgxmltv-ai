using EpgXmlAi.Llm;
using EpgXmlAi.Models;
using EpgXmlAi.Workflows;
using Spectre.Console;

namespace EpgXmlAi.Infrastructure;

public sealed class NewsroomTrace
{
  private readonly Lock _gate = new();

  public NewsroomTrace()
  {
    ConfigureConsoleWidth();
  }

  private static void ConfigureConsoleWidth()
  {
    // Respect explicit COLUMNS if set; otherwise widen non-TTY / CI output
    // (GitHub Actions redirects stdout, so Spectre.Console defaults to 80 cols).
    if (int.TryParse(Environment.GetEnvironmentVariable("COLUMNS"), out var cols) && cols >= 80)
    {
      AnsiConsole.Profile.Width = cols;
      return;
    }

    bool isCi = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"))
             || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI"));
    if ((isCi || Console.IsOutputRedirected) && AnsiConsole.Profile.Width < 160)
    {
      AnsiConsole.Profile.Width = 160;
    }
  }

  public void Banner(string league, RunOptions opts, bool hasFreeKey, bool hasPaidKey, GeminiServices? gemini)
  {
    lock (_gate)
    {
      string mode;
      string models;

      if (opts.NoAi || (!hasFreeKey && !hasPaidKey))
      {
        mode = "[yellow]Deterministic (--no-ai / no API key)[/]";
        models = "[dim]none (template-only)[/]";
      }
      else if (!string.IsNullOrWhiteSpace(opts.CompareModel))
      {
        mode = hasPaidKey
            ? $"[bold magenta]3-Tier Model Comparison[/] ([green]Free[/] vs. [cyan]Mid Paid[/] vs. [yellow]Flagship Paid[/])"
            : "[bold magenta]Model Comparison[/] ([yellow]No GEMINI_PAID_API_KEY — using Free key[/])";
        models = !string.IsNullOrWhiteSpace(opts.MidCompareModel)
            ? $"T1=[green]{Markup.Escape(opts.GeminiModel)}[/] [dim](Free)[/]  |  T2=[cyan]{Markup.Escape(opts.MidCompareModel)}[/] [dim](Mid Paid)[/]  |  T3=[yellow]{Markup.Escape(opts.CompareModel)}[/] [dim](Flagship Paid)[/]"
            : $"Baseline=[cyan]{Markup.Escape(opts.GeminiModel)}[/] [dim](Free $0.00)[/]  vs.  Premium=[yellow]{Markup.Escape(opts.CompareModel)}[/] [dim](Paid)[/]";
      }
      else if (gemini is not null && gemini.FastUsesPaidKey && gemini.DeepUsesPaidKey)
      {
        mode = $"[yellow]Live Gemini API (Paid Key — ${opts.PrepaidBudgetUsd:F2} Prepaid Credit)[/]";
        models = $"Triage=[yellow]{Markup.Escape(gemini.FastModel)}[/]  |  Quick=[yellow]{Markup.Escape(gemini.QuickModel)}[/]  |  Deep=[yellow]{Markup.Escape(gemini.DeepModel)}[/]";
      }
      else if (gemini is not null && (gemini.QuickUsesPaidKey || gemini.DeepUsesPaidKey))
      {
        mode = $"[green]3-Tier Hybrid[/] ([dim]Free Triage + Paid Gemini 4 Quick/Deep[/])";
        models = $"T1=[green]{Markup.Escape(gemini.FastModel)}[/] [dim](Free)[/]  |  T2=[cyan]{Markup.Escape(gemini.QuickModel)}[/] [dim]({(gemini.QuickUsesPaidKey ? "Paid" : "Free")})[/]  |  T3=[yellow]{Markup.Escape(gemini.DeepModel)}[/] [dim]({(gemini.DeepUsesPaidKey ? "Paid" : "Free")})[/]";
      }
      else
      {
        mode = "[green]Live Gemini API (Free Tier — $0.00)[/]";
        models = $"[cyan]{Markup.Escape(opts.GeminiModel)}[/] [dim](tiering: 0-token Reuse/Template + Fast/Deep Desks)[/]";
      }

      var cacheMode = !string.IsNullOrWhiteSpace(opts.CompareModel)
          ? "[magenta]Comparison Mode (fresh apples-to-apples)[/]"
          : opts.IgnoreCache
              ? "[yellow]Bypassed (--ignore-cache)[/]"
              : "[green]Active (Long-Term Memory)[/]";

      var keysInfo = (hasFreeKey, hasPaidKey) switch
      {
        (true, true) => $"[green]Free Key[/] + [yellow]Paid Key (${opts.PrepaidBudgetUsd:F2} prepaid)[/]",
        (true, false) => "[green]Free Key only ($0.00)[/]",
        (false, true) => $"[yellow]Paid Key only (${opts.PrepaidBudgetUsd:F2} prepaid)[/]",
        _ => "[dim]none[/]"
      };

      var grid = new Grid().AddColumn(new GridColumn().NoWrap()).AddColumn();
      grid.AddRow("[bold]League:[/]", $"[white]{Markup.Escape(league)}[/]   [bold]Window:[/] [white]-{opts.DaysBack}d .. +{opts.DaysAhead}d[/]");
      grid.AddRow("[bold]Mode:[/]", $"{mode}");
      grid.AddRow("[bold]Keys/Mem:[/]", $"{keysInfo}   [bold]Memory:[/] {cacheMode}");
      grid.AddRow("[bold]Models:[/]", models);
      grid.AddRow("[bold]Budget:[/]", $"[green]Deep≤{opts.DeepMax}[/], [blue]Quick≤{opts.QuickMax}[/], rest → [cyan]Reuse[/]/[grey]Template[/]   [dim](playbook cap: ${opts.PrepaidBudgetUsd:F2})[/]");

      var panel = new Panel(grid)
          .Header("[bold cyan] Better Guide Data (epgxml-ai) — Agentic Sports EPG Newsroom [/]")
          .Border(BoxBorder.Rounded)
          .BorderStyle(new Style(Color.Cyan1));

      AnsiConsole.Write(panel);
      AnsiConsole.WriteLine();
    }
  }

  public void Stage(string executorId, string detail = "")
  {
    lock (_gate)
    {
      var suffix = string.IsNullOrEmpty(detail) ? "" : $" [dim]— {Markup.Escape(detail)}[/]";
      AnsiConsole.Write(new Rule($"[bold yellow]STAGE {Markup.Escape(executorId)}[/]{suffix}").LeftJustified());
    }
  }

  public void Info(string message)
  {
    lock (_gate)
    {
      AnsiConsole.MarkupLine($"  [dim]•[/] {Markup.Escape(message)}");
    }
  }

  public void Warn(string message)
  {
    lock (_gate)
    {
      AnsiConsole.MarkupLine($"  [yellow]![/] {Markup.Escape(message)}");
    }
  }

  public void AgentTurn(string agentName, string summary)
  {
    lock (_gate)
    {
      AnsiConsole.MarkupLine($"  [bold magenta]🤖 {Markup.Escape(agentName)}[/] [dim]→[/] {Markup.Escape(summary)}");
    }
  }

  public void ToolCall(string agentName, string toolName, string argsSummary)
  {
    lock (_gate)
    {
      AnsiConsole.MarkupLine($"    [cyan]🔧 {Markup.Escape(agentName)}.{Markup.Escape(toolName)}[/]([dim]{Markup.Escape(Truncate(argsSummary, 110))}[/])");
    }
  }

  public void ToolResult(string toolName, string resultSummary)
  {
    lock (_gate)
    {
      AnsiConsole.MarkupLine($"       [dim]↳ {Markup.Escape(toolName)}: {Markup.Escape(Truncate(resultSummary, 130))}[/]");
    }
  }

  public void RagHits(string source, string query, IReadOnlyList<RetrievedChunk> hits)
  {
    lock (_gate)
    {
      AnsiConsole.MarkupLine($"    [green]📚 RAG ({Markup.Escape(source)})[/] query=[dim]\"{Markup.Escape(Truncate(query, 70))}\"[/] → [white]{hits.Count}[/] hit(s)");
      foreach (var h in hits.Take(3))
      {
        AnsiConsole.MarkupLine($"       [dim]score={h.FinalScore:F2} (sim={h.Similarity:F2})[/] {Markup.Escape(Truncate(h.Chunk.Headline, 90))}");
      }
    }
  }

  public void Decision(GameAssignment assignment)
  {
    lock (_gate)
    {
      var color = assignment.Tier switch
      {
        DeskTier.Deep => "bold green",
        DeskTier.Quick => "blue",
        DeskTier.Reuse => "cyan",
        _ => "grey"
      };
      AnsiConsole.MarkupLine(
          $"  [dim]⚖[/] [{color}]{assignment.Tier,-8}[/] [white]{Markup.Escape(assignment.Game.MatchupLabel),-42}[/] [dim]{Markup.Escape(Truncate(assignment.Reason, 78))}[/]");
    }
  }

  public void EditorFeedback(string matchup, int iteration, bool approved, string feedback)
  {
    lock (_gate)
    {
      var icon = approved ? "[green]✓ APPROVED[/]" : "[yellow]↺ REVISE[/]";
      AnsiConsole.MarkupLine($"    [bold]Editor[/] ({Markup.Escape(matchup)}, iter {iteration}): {icon} [dim]{Markup.Escape(Truncate(feedback, 110))}[/]");
    }
  }

  public void BeforeAfterTable(IReadOnlyList<DescribedGame> results)
  {
    lock (_gate)
    {
      AnsiConsole.WriteLine();
      AnsiConsole.Write(new Rule("[bold cyan]Before / After: Template vs. Agentic EPG Descriptions[/]").LeftJustified());
      var table = new Table().Border(TableBorder.Rounded).Expand();
      table.AddColumn("[bold]Matchup[/]");
      table.AddColumn("[bold]Tier[/]");
      table.AddColumn("[bold]Tools & Review[/]");
      table.AddColumn("[bold]Before (Template)[/]");
      table.AddColumn("[bold]After (Final EPG Copy)[/]");

      foreach (var r in results)
      {
        var tierStyle = r.Tier switch
        {
          DeskTier.Deep => "[bold green]Deep[/]",
          DeskTier.Quick => "[blue]Quick[/]",
          DeskTier.Reuse => "[cyan]Reuse[/]",
          _ => "[grey]Template[/]"
        };
        var billingTag = r.UsedPaidKey ? "\n[yellow](Paid)[/]" : "";
        var extra = r.FellBackToTemplate ? "\n[yellow](fallback)[/]" : "";

        string toolsCell;
        if (r.Tier == DeskTier.Reuse)
        {
          toolsCell = "[cyan]memory-cache[/]\n[dim](0 tokens)[/]";
        }
        else
        {
          var rawTools = r.ToolsUsed.Count > 0
              ? string.Join(", ", r.ToolsUsed.Distinct())
              : "—";
          toolsCell = Markup.Escape(rawTools);
          if (r.EditorIterations > 0 && r.Tier == DeskTier.Deep)
            toolsCell += $"\n[dim](Editor: {r.EditorIterations} iter)[/]";
        }

        table.AddRow(
            Markup.Escape(r.Game.MatchupLabel),
            tierStyle + billingTag + extra,
            toolsCell,
            $"[dim]{Markup.Escape(r.TemplateDescription)}[/]",
            Markup.Escape(r.FinalDescription));
      }

      AnsiConsole.Write(table);
    }
  }

  public void RunSummary(NewsroomRunResult result, RunOptions options)
  {
    lock (_gate)
    {
      var m = result.Metrics;
      AnsiConsole.WriteLine();
      AnsiConsole.Write(new Rule("[bold green]Token Utilization, Memory & Cost Summary[/]").LeftJustified());

      if (m.ByAgent.Count > 0)
      {
        var usageTable = new Table().Border(TableBorder.Rounded);
        usageTable.AddColumn(new TableColumn("[bold]Agent[/]").NoWrap());
        usageTable.AddColumn(new TableColumn("[bold]Model[/]").NoWrap());
        usageTable.AddColumn(new TableColumn("[bold]Billing[/]").NoWrap());
        usageTable.AddColumn(new TableColumn("[bold]Calls[/]").RightAligned());
        usageTable.AddColumn(new TableColumn("[bold]Prompt[/]").RightAligned());
        usageTable.AddColumn(new TableColumn("[bold]Output[/]").RightAligned());
        usageTable.AddColumn(new TableColumn("[bold]Total[/]").RightAligned());
        usageTable.AddColumn(new TableColumn("[bold]Billed[/]").RightAligned());
        usageTable.AddColumn(new TableColumn("[bold]PAYG Equiv.[/]").RightAligned());

        foreach (var a in m.ByAgent)
        {
          var billingCell = a.IsPaidKey ? "[yellow]Paid[/]" : "[green]Free[/]";
          var billedCell = a.IsPaidKey ? $"[yellow]${a.ActualBilledUsd:F5}[/]" : "[green]$0.00000[/]";
          usageTable.AddRow(
              $"[magenta]{Markup.Escape(a.Agent)}[/]",
              $"[dim]{Markup.Escape(a.Model)}[/]",
              billingCell,
              $"{a.Calls:N0}",
              $"{a.InputTokens:N0}",
              $"{a.OutputTokens:N0}",
              $"[white]{a.TotalTokens:N0}[/]",
              billedCell,
              $"[dim]${a.PaygEquivalentUsd:F5}[/]");
        }

        usageTable.AddEmptyRow();
        usageTable.AddRow(
            "[bold white]TOTAL[/]",
            "",
            m.PaidLlmCalls > 0 ? "[yellow]Mixed/Paid[/]" : "[green]Free[/]",
            $"[bold]{m.TotalLlmCalls:N0}[/]",
            $"[bold]{m.TotalInputTokens:N0}[/]",
            $"[bold]{m.TotalOutputTokens:N0}[/]",
            $"[bold cyan]{m.TotalTokens:N0}[/]",
            m.ActualBilledUsd > 0 ? $"[bold yellow]${m.ActualBilledUsd:F5}[/]" : "[bold green]$0.00000[/]",
            $"[dim]${m.PaygEquivalentUsd:F5}[/]");

        AnsiConsole.Write(usageTable);
      }
      else
      {
        AnsiConsole.MarkupLine("  [bold cyan]0 Gemini chat calls made[/] — 100% served from long-term memory and/or deterministic templates.");
      }

      var ragLine = m.RagQueries > 0
          ? $"Indexed [white]{m.ArticlesFetched}[/] articles ([white]{m.ChunksIndexed}[/] chunks, ~[white]{m.FullCorpusEstTokensPerQuery:N0}[/] tok) → retrieved avg ~[green]{m.AvgRetrievedEstTokensPerQuery:N0}[/] tok/query ([bold green]{m.RagTokenReductionPercent:F1}% token reduction[/])"
          : $"Indexed [white]{m.ArticlesFetched}[/] articles ([white]{m.ChunksIndexed}[/] chunks, ~[white]{m.FullCorpusEstTokensPerQuery:N0}[/] tok) — 0 RAG queries needed this run";

      var memoryLine =
          $"Descriptions: [cyan]{m.MemoryHits}[/] reused, [green]{m.MemorySaved}[/] newly saved ([white]{m.ActiveCachedDescriptions}[/] active)  |  " +
          $"Embeddings: [cyan]{m.EmbeddingCacheHits}[/] cached, [green]{m.NewEmbeddings}[/] new";

      var tiersLine =
          $"Games: [white]{result.Games.Count}[/]  (" +
          $"Deep=[green]{result.CountsByTier.GetValueOrDefault(DeskTier.Deep)}[/], " +
          $"Quick=[blue]{result.CountsByTier.GetValueOrDefault(DeskTier.Quick)}[/], " +
          $"Reuse=[cyan]{result.CountsByTier.GetValueOrDefault(DeskTier.Reuse)}[/], " +
          $"Template=[grey]{result.CountsByTier.GetValueOrDefault(DeskTier.Template)}[/])  |  " +
          $"Elapsed: [white]{m.ElapsedSeconds:F1}s[/]";

      var ledger = m.PrepaidLedger;
      var thisRunBilled = m.ActualBilledUsd > 0
          ? $"[bold yellow]${m.ActualBilledUsd:F5}[/] [dim](Paid key)[/]"
          : "[bold green]$0.00[/] [dim](Free Tier)[/]";

      var budgetStatus = ledger is not null
          ? $"Prepaid Credit Used: [white]${ledger.CumulativePaidUsd:F5} / ${ledger.PrepaidBudgetUsd:F2}[/] ([bold green]${ledger.RemainingUsd:F4} remaining ✓[/])"
          : $"Budget: [bold green]${m.ActualBilledUsd:F5} / ${options.PrepaidBudgetUsd:F2} ✓[/]";

      var costLine = $"This Run Billed: {thisRunBilled}  |  PAYG Equiv.: [white]${m.PaygEquivalentUsd:F5}[/]  |  {budgetStatus}";

      var summaryGrid = new Grid().AddColumn(new GridColumn().NoWrap()).AddColumn();
      summaryGrid.AddRow("[bold]Slate:[/]", tiersLine);
      summaryGrid.AddRow("[bold]RAG Savings:[/]", ragLine);
      summaryGrid.AddRow("[bold]Long-Term Mem:[/]", memoryLine);
      summaryGrid.AddRow("[bold]Cost & Budget:[/]", costLine);
      summaryGrid.AddRow("[bold]Outputs:[/]",
          $"[white]{Markup.Escape(result.XmlPath)}[/] ([dim]{result.XmlBytes:N0} B[/]), " +
          $"[white]{Markup.Escape(result.GzPath)}[/], " +
          $"[white]{Markup.Escape(result.ReportPath)}[/], " +
          $"[cyan]{Markup.Escape(result.PreviewHtmlPath)}[/]");

      var panel = new Panel(summaryGrid)
          .Header("[bold green] Run Summary [/]")
          .Border(BoxBorder.Rounded)
          .BorderStyle(new Style(Color.Green));

      AnsiConsole.Write(panel);
    }
  }

  public void ComparisonSummary(ModelComparisonResult r, RunOptions options)
  {
    lock (_gate)
    {
      bool hasMid = r.MidModel is not null && r.MidMetrics is not null;
      AnsiConsole.WriteLine();
      var headerText = hasMid
          ? $"3-Tier Comparison: {Markup.Escape(r.BaselineModel)} (Free) vs. {Markup.Escape(r.MidModel!)} (Mid Paid) vs. {Markup.Escape(r.PremiumModel)} (Flagship Paid)"
          : $"Side-by-Side Comparison: {Markup.Escape(r.BaselineModel)} (Free) vs. {Markup.Escape(r.PremiumModel)} (Paid)";
      AnsiConsole.Write(new Rule($"[bold magenta]{headerText}[/]").LeftJustified());

      var copyTable = new Table().Border(TableBorder.Rounded).Expand();
      copyTable.AddColumn("[bold]Matchup[/]");
      copyTable.AddColumn("[bold]Desk[/]");
      copyTable.AddColumn($"[bold green]T1 Free: {Markup.Escape(r.BaselineModel)}[/]");
      if (hasMid) copyTable.AddColumn($"[bold cyan]T2 Mid: {Markup.Escape(r.MidModel!)}[/]");
      copyTable.AddColumn($"[bold yellow]T3 Flagship: {Markup.Escape(r.PremiumModel)}[/]");

      foreach (var p in r.Pairs)
      {
        var tierStyle = p.Tier == DeskTier.Deep ? "[bold green]Deep[/]" : "[blue]Quick[/]";
        if (hasMid)
        {
          copyTable.AddRow(
              Markup.Escape(p.Game.MatchupLabel),
              tierStyle,
              Markup.Escape(p.BaselineResult.FinalDescription),
              Markup.Escape(p.MidResult?.FinalDescription ?? "—"),
              Markup.Escape(p.PremiumResult.FinalDescription));
        }
        else
        {
          copyTable.AddRow(
              Markup.Escape(p.Game.MatchupLabel),
              tierStyle,
              Markup.Escape(p.BaselineResult.FinalDescription),
              Markup.Escape(p.PremiumResult.FinalDescription));
        }
      }
      AnsiConsole.Write(copyTable);

      AnsiConsole.WriteLine();
      AnsiConsole.Write(new Rule("[bold cyan]Cost, Token & Latency Comparison ($25.00 Prepaid Credit Context)[/]").LeftJustified());

      string RunsPerBudget(double perRun) =>
          perRun <= 0 ? "[green]Unlimited (Free)[/]" : $"[white]~{(int)(options.PrepaidBudgetUsd / perRun):N0} runs[/]";

      double allPremUsd = r.PremiumMetrics.PaygEquivalentUsd;
      double threeTierPct = allPremUsd > 0 ? Math.Max(0, (1.0 - (r.HybridThreeTierUsd / allPremUsd)) * 100.0) : 0;
      double deepOnlyPct = allPremUsd > 0 ? Math.Max(0, (1.0 - (r.HybridDeepOnlyUsd / allPremUsd)) * 100.0) : 0;

      var econTable = new Table().Border(TableBorder.Rounded);
      econTable.AddColumn(new TableColumn("[bold]Configuration[/]").NoWrap());
      econTable.AddColumn(new TableColumn("[bold]Billing[/]").NoWrap());
      econTable.AddColumn(new TableColumn("[bold]Calls[/]").RightAligned());
      econTable.AddColumn(new TableColumn("[bold]Total Tok[/]").RightAligned());
      econTable.AddColumn(new TableColumn("[bold]Time[/]").RightAligned());
      econTable.AddColumn(new TableColumn("[bold]Billed[/]").RightAligned());
      econTable.AddColumn(new TableColumn($"[bold]Runs / ${options.PrepaidBudgetUsd:F0}[/]").RightAligned());

      econTable.AddRow(
          $"T1 Fast Free ({Markup.Escape(r.BaselineModel)})",
          "[green]Free[/]",
          $"{r.BaselineMetrics.TotalLlmCalls:N0}",
          $"{r.BaselineMetrics.TotalTokens:N0}",
          $"{r.BaselineDeskSeconds:F1}s",
          "[green]$0.00000[/]",
          RunsPerBudget(0));

      if (hasMid)
      {
        econTable.AddRow(
            $"T2 Mid Paid ({Markup.Escape(r.MidModel!)})",
            "[cyan]Paid[/]",
            $"{r.MidMetrics!.TotalLlmCalls:N0}",
            $"{r.MidMetrics.TotalTokens:N0}",
            $"{r.MidDeskSeconds:F1}s",
            $"[cyan]${r.MidMetrics.ActualBilledUsd:F5}[/]",
            RunsPerBudget(r.MidMetrics.ActualBilledUsd));
      }

      econTable.AddRow(
          $"T3 Flagship Paid ({Markup.Escape(r.PremiumModel)})",
          "[yellow]Paid[/]",
          $"{r.PremiumMetrics.TotalLlmCalls:N0}",
          $"{r.PremiumMetrics.TotalTokens:N0}",
          $"{r.PremiumDeskSeconds:F1}s",
          $"[yellow]${r.PremiumMetrics.ActualBilledUsd:F5}[/]",
          RunsPerBudget(r.PremiumMetrics.ActualBilledUsd));

      if (hasMid)
      {
        econTable.AddRow(
            $"[bold cyan]3-Tier Hybrid[/] [dim](Free Triage + Mid Quick + Flagship Deep)[/]",
            "[cyan]Free+Paid[/]",
            "—", "—", "—",
            $"[bold cyan]${r.HybridThreeTierUsd:F5}[/] [dim](-{threeTierPct:F0}%)[/]",
            RunsPerBudget(r.HybridThreeTierUsd));
      }

      econTable.AddRow(
          $"[bold green]2-Tier Hybrid[/] [dim](Free Triage/Quick + Flagship Deep only)[/]",
          "[green]Free+Paid[/]",
          "—", "—", "—",
          $"[bold green]${r.HybridDeepOnlyUsd:F5}[/] [dim](-{deepOnlyPct:F0}%)[/]",
          RunsPerBudget(r.HybridDeepOnlyUsd));

      AnsiConsole.Write(econTable);

      double thisRunPaid = (r.MidMetrics?.ActualBilledUsd ?? 0) + r.PremiumMetrics.ActualBilledUsd;
      var ledgerGrid = new Grid().AddColumn(new GridColumn().NoWrap()).AddColumn();
      ledgerGrid.AddRow("[bold]This Comparison:[/]",
          $"Paid tiers billed: [bold yellow]${thisRunPaid:F5}[/]  |  Free T1 + shared triage: [bold green]$0.00[/]");
      ledgerGrid.AddRow("[bold]$25 Prepaid Credit:[/]",
          $"Cumulative Paid Spend: [white]${r.PrepaidLedger.CumulativePaidUsd:F5} / ${r.PrepaidLedger.PrepaidBudgetUsd:F2}[/]  |  Remaining: [bold green]${r.PrepaidLedger.RemainingUsd:F4} ✓[/]  ([dim]{r.PrepaidLedger.PaidRunsRecorded} paid run(s) logged[/])");
      ledgerGrid.AddRow("[bold]Reports & EPG:[/]", $"[white]{Markup.Escape(r.ReportPath)}[/]  |  [cyan]{Markup.Escape(r.PreviewHtmlPath)}[/]");

      var panel = new Panel(ledgerGrid)
          .Header("[bold magenta] Prepaid Budget Ledger ($25.00 Playbook Allotment) [/]")
          .Border(BoxBorder.Rounded)
          .BorderStyle(new Style(Color.Magenta1));
      AnsiConsole.Write(panel);
    }
  }

  private static string Truncate(string s, int max)
  {
    if (string.IsNullOrEmpty(s)) return "";
    var flat = s.Replace('\r', ' ').Replace('\n', ' ').Trim();
    return flat.Length <= max ? flat : flat[..(max - 1)] + "…";
  }
}
