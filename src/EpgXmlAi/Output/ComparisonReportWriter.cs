using System.Text;
using EpgXmlAi.Llm;
using EpgXmlAi.Models;
using EpgXmlAi.Workflows;

namespace EpgXmlAi.Output;

public static class ComparisonReportWriter
{
  public static async Task WriteAsync(
      ModelComparisonResult r,
      RunOptions options,
      CancellationToken ct = default)
  {
    var dir = Path.GetDirectoryName(r.ReportPath);
    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

    var (baseIn, baseOut) = UsageTracker.GetModelRatesPer1M(r.BaselineModel);
    var (premIn, premOut) = UsageTracker.GetModelRatesPer1M(r.PremiumModel);
    bool hasMid = r.MidModel is not null && r.MidMetrics is not null;

    double allPremiumDeskUsd = r.PremiumMetrics.PaygEquivalentUsd;
    double threeTierSavingsPct = allPremiumDeskUsd > 0
        ? Math.Max(0, (1.0 - (r.HybridThreeTierUsd / allPremiumDeskUsd)) * 100.0)
        : 0;
    double deepOnlySavingsPct = allPremiumDeskUsd > 0
        ? Math.Max(0, (1.0 - (r.HybridDeepOnlyUsd / allPremiumDeskUsd)) * 100.0)
        : 0;

    string RunsPerBudget(double perRunUsd) =>
        perRunUsd <= 0 ? "Unlimited (Free Tier)" : $"~{(int)(options.PrepaidBudgetUsd / perRunUsd):N0} runs";

    var titleSuffix = hasMid
        ? $"`{r.BaselineModel}` (Free) vs. `{r.MidModel}` (Mid Paid) vs. `{r.PremiumModel}` (Flagship Paid)"
        : $"`{r.BaselineModel}` (Free) vs. `{r.PremiumModel}` (Paid)";

    var sb = new StringBuilder();
    sb.AppendLine($"# Model Comparison Report — {r.LeagueName}: {titleSuffix}");
    sb.AppendLine();
    sb.AppendLine($"- **Generated (UTC):** {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss 'UTC'}");
    sb.AppendLine($"- **Slate Tested:** {r.TotalSlateGames} total game(s) — **{r.Pairs.Count} AI-enriched game(s)** compared apples-to-apples on the exact same schedule, RAG corpus, and Producer assignments");
    sb.AppendLine($"- **Tier 1 — Fast Free (`{r.BaselineModel}`):** Actual billed **$0.00** *(2026 ref: ${baseIn:F2}/1M in, ${baseOut:F2}/1M out)*");
    if (hasMid)
    {
      var (midIn, midOut) = UsageTracker.GetModelRatesPer1M(r.MidModel!);
      sb.AppendLine($"- **Tier 2 — Mid Paid (`{r.MidModel}`):** Actual billed **${r.MidMetrics!.ActualBilledUsd:F5}** *(2026 rate: ${midIn:F2}/1M in, ${midOut:F2}/1M out)*");
    }
    sb.AppendLine($"- **Tier 3 — Flagship Paid (`{r.PremiumModel}`):** Actual billed **${r.PremiumMetrics.ActualBilledUsd:F5}** *(2026 rate: ${premIn:F2}/1M in, ${premOut:F2}/1M out)*");
    sb.AppendLine($"- **Prepaid Credit Balance:** **${r.PrepaidLedger.CumulativePaidUsd:F5} / ${r.PrepaidLedger.PrepaidBudgetUsd:F2} spent** (**${r.PrepaidLedger.RemainingUsd:F5} remaining** across {r.PrepaidLedger.PaidRunsRecorded} paid run(s))");
    sb.AppendLine();

    sb.AppendLine("## Side-by-Side EPG Copy Comparison");
    sb.AppendLine();
    if (hasMid)
    {
      sb.AppendLine($"| Matchup | Desk | No-AI Template | Tier 1: Free (`{r.BaselineModel}`) | Tier 2: Mid Paid (`{r.MidModel}`) | Tier 3: Flagship Paid (`{r.PremiumModel}`) |");
      sb.AppendLine("| :--- | :--- | :--- | :--- | :--- | :--- |");
      foreach (var p in r.Pairs)
      {
        sb.AppendLine(
            $"| {Esc(p.Game.MatchupLabel)} | {p.Tier} | {Esc(p.TemplateDescription)} | {Esc(p.BaselineResult.FinalDescription)} | {Esc(p.MidResult?.FinalDescription ?? "—")} | {Esc(p.PremiumResult.FinalDescription)} |");
      }
    }
    else
    {
      sb.AppendLine($"| Matchup | Desk | No-AI Template | Tier 1: Free (`{r.BaselineModel}`) | Tier 3: Flagship Paid (`{r.PremiumModel}`) |");
      sb.AppendLine("| :--- | :--- | :--- | :--- | :--- |");
      foreach (var p in r.Pairs)
      {
        sb.AppendLine(
            $"| {Esc(p.Game.MatchupLabel)} | {p.Tier} | {Esc(p.TemplateDescription)} | {Esc(p.BaselineResult.FinalDescription)} | {Esc(p.PremiumResult.FinalDescription)} |");
      }
    }
    sb.AppendLine();

    sb.AppendLine("## Cost, Tokens & Latency Breakdown");
    sb.AppendLine();
    sb.AppendLine("| Configuration | Billing | Calls | Prompt Tok | Output+Think Tok | Total Tok | Time | Actual Billed | Runs / $25 |");
    sb.AppendLine("| :--- | :--- | ---: | ---: | ---: | ---: | ---: | ---: | :--- |");
    sb.AppendLine(
        $"| **Shared Triage** (`Producer` on `{r.BaselineModel}`) | Free | {r.TriageMetrics.TotalLlmCalls:N0} | {r.TriageMetrics.TotalInputTokens:N0} | {r.TriageMetrics.TotalOutputTokens:N0} | {r.TriageMetrics.TotalTokens:N0} | — | **$0.00000** | Unlimited |");
    sb.AppendLine(
        $"| **Tier 1: Fast Free** (`{r.BaselineModel}` all desks) | Free | {r.BaselineMetrics.TotalLlmCalls:N0} | {r.BaselineMetrics.TotalInputTokens:N0} | {r.BaselineMetrics.TotalOutputTokens:N0} | {r.BaselineMetrics.TotalTokens:N0} | {r.BaselineDeskSeconds:F1}s | **$0.00000** | Unlimited |");
    if (hasMid)
    {
      sb.AppendLine(
          $"| **Tier 2: Mid Paid** (`{r.MidModel}` all desks) | Paid | {r.MidMetrics!.TotalLlmCalls:N0} | {r.MidMetrics.TotalInputTokens:N0} | {r.MidMetrics.TotalOutputTokens:N0} | {r.MidMetrics.TotalTokens:N0} | {r.MidDeskSeconds:F1}s | **${r.MidMetrics.ActualBilledUsd:F5}** | {RunsPerBudget(r.MidMetrics.ActualBilledUsd)} |");
    }
    sb.AppendLine(
        $"| **Tier 3: Flagship Paid** (`{r.PremiumModel}` all desks) | Paid | {r.PremiumMetrics.TotalLlmCalls:N0} | {r.PremiumMetrics.TotalInputTokens:N0} | {r.PremiumMetrics.TotalOutputTokens:N0} | {r.PremiumMetrics.TotalTokens:N0} | {r.PremiumDeskSeconds:F1}s | **${r.PremiumMetrics.ActualBilledUsd:F5}** | {RunsPerBudget(r.PremiumMetrics.ActualBilledUsd)} |");
    if (hasMid)
    {
      sb.AppendLine(
          $"| **3-Tier Hybrid** (Free Triage + `{r.MidModel}` Quick + `{r.PremiumModel}` Deep) | Free + Paid | — | — | — | — | — | **${r.HybridThreeTierUsd:F5}** | {RunsPerBudget(r.HybridThreeTierUsd)} *({threeTierSavingsPct:F1}% cheaper than all-Flagship)* |");
    }
    sb.AppendLine(
        $"| **2-Tier Hybrid** (Free Triage/Quick + `{r.PremiumModel}` Deep only) | Free + Paid | — | — | — | — | — | **${r.HybridDeepOnlyUsd:F5}** | {RunsPerBudget(r.HybridDeepOnlyUsd)} *({deepOnlySavingsPct:F1}% cheaper than all-Flagship)* |");
    sb.AppendLine();

    sb.AppendLine("## Per-Agent Token Breakdown");
    sb.AppendLine();
    sb.AppendLine("| Tier | Agent | Model | Billing | Calls | Prompt | Output+Think | Total | Actual Billed |");
    sb.AppendLine("| :--- | :--- | :--- | :--- | ---: | ---: | ---: | ---: | ---: |");
    foreach (var a in r.BaselineMetrics.ByAgent)
      sb.AppendLine($"| Tier 1 (Free) | {Esc(a.Agent)} | `{Esc(a.Model)}` | Free | {a.Calls:N0} | {a.InputTokens:N0} | {a.OutputTokens:N0} | {a.TotalTokens:N0} | $0.00000 |");
    if (hasMid)
    {
      foreach (var a in r.MidMetrics!.ByAgent)
        sb.AppendLine($"| Tier 2 (Mid Paid) | {Esc(a.Agent)} | `{Esc(a.Model)}` | Paid | {a.Calls:N0} | {a.InputTokens:N0} | {a.OutputTokens:N0} | {a.TotalTokens:N0} | ${a.ActualBilledUsd:F5} |");
    }
    foreach (var a in r.PremiumMetrics.ByAgent)
      sb.AppendLine($"| Tier 3 (Flagship) | {Esc(a.Agent)} | `{Esc(a.Model)}` | Paid | {a.Calls:N0} | {a.InputTokens:N0} | {a.OutputTokens:N0} | {a.TotalTokens:N0} | ${a.ActualBilledUsd:F5} |");

    await File.WriteAllTextAsync(r.ReportPath, sb.ToString(), ct);
  }

  private static string Esc(string s) => s.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
}
