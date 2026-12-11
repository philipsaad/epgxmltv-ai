using System.Globalization;
using System.Text;
using EpgXmlAi.Agents;
using EpgXmlAi.Espn;
using EpgXmlAi.Infrastructure;
using EpgXmlAi.Leagues;
using EpgXmlAi.Llm;
using EpgXmlAi.Models;
using EpgXmlAi.Rag;
using EpgXmlAi.Workflows;
using Microsoft.Agents.AI.Workflows;

Console.OutputEncoding = Encoding.UTF8;

LoadDotEnv();

if (!TryParseArgs(args, out var options, out var isHelp))
  return isHelp ? 0 : 1;

ILeagueProfile league = options.League.ToLowerInvariant() switch
{
  "nba" => new NbaProfile(),
  "epl" => new EplProfile(),
  "laliga" => new LaLigaProfile(),
  "seriea" => new SerieAProfile(),
  _ => throw new ArgumentException($"Unsupported league '{options.League}'. Use 'nba', 'epl', 'laliga', or 'seriea'.")
};

var freeKey = !string.IsNullOrWhiteSpace(options.GeminiKey)
    ? options.GeminiKey
    : Environment.GetEnvironmentVariable("GEMINI_API_KEY");
var paidKey = options.FreeOnly
    ? null
    : (!string.IsNullOrWhiteSpace(options.PaidGeminiKey)
        ? options.PaidGeminiKey
        : Environment.GetEnvironmentVariable("GEMINI_PAID_API_KEY"));

bool hasFreeKey = !string.IsNullOrWhiteSpace(freeKey);
bool hasPaidKey = !string.IsNullOrWhiteSpace(paidKey);

var trace = new NewsroomTrace();
var usage = new UsageTracker();
var ledger = new SpendLedger(options.SpendLedgerPath ?? "cache/spend-ledger.json", options.PrepaidBudgetUsd);
var initialLedger = await ledger.LoadSnapshotAsync();

// Hard pre-flight $25.00 budget cutoff: automatically downgrade Paid -> Free (or Template) if cap is reached
if (hasPaidKey && initialLedger.IsBudgetExhausted)
{
  if (hasFreeKey)
  {
    trace.Warn($"Prepaid budget cap reached (${initialLedger.CumulativePaidUsd:F2} / ${initialLedger.PrepaidBudgetUsd:F2}); disabling Paid key and running Free Tier ($0.00).");
    paidKey = null;
    hasPaidKey = false;
    options = options with { FreeOnly = true };
  }
  else
  {
    trace.Warn($"Prepaid budget cap reached (${initialLedger.CumulativePaidUsd:F2} / ${initialLedger.PrepaidBudgetUsd:F2}) and no Free key set; falling back to No-AI templates.");
    hasPaidKey = false;
    options = options with { NoAi = true };
  }
}

// Auto-select 3-AI-tier Gemini 4 ladder when GEMINI_PAID_API_KEY is active (unless --free-only)
if (hasPaidKey && !options.FreeOnly)
{
  if (string.IsNullOrWhiteSpace(options.QuickModel))
    options = options with { QuickModel = RunOptions.DefaultPaidMidModel };

  if (string.IsNullOrWhiteSpace(options.DeepModel))
    options = options with { DeepModel = RunOptions.DefaultPaidDeepModel };

  if ((options.UsePaidForAll || !hasFreeKey) && !options.ModelExplicitlySet)
    options = options with { GeminiModel = RunOptions.DefaultPaidMidModel };
}

bool useAi = !options.NoAi && (hasFreeKey || hasPaidKey);

using var espn = new EspnClient(league, trace);
using var gemini = useAi ? GeminiServices.Create(freeKey, paidKey, options, usage, trace, initialLedger.RemainingUsd) : null;
var embCache = new EmbeddingCache(options.EmbeddingCachePath ?? "cache/rag-embeddings.json");

// Side-by-side Free vs. Paid Gemini 4 model comparison mode (--compare / --compare-model <id>)
if (!string.IsNullOrWhiteSpace(options.CompareModel))
{
  if (gemini is null)
  {
    trace.Warn("--compare / --compare-model requires AI mode and at least one API key (GEMINI_API_KEY / GEMINI_PAID_API_KEY).");
    return 1;
  }

  trace.Banner(league.DisplayName, options, hasFreeKey, hasPaidKey, gemini);
  var comparison = await ModelComparisonRunner.RunAsync(league, options, espn, gemini, embCache, ledger, trace);
  trace.ComparisonSummary(comparison, options);
  return 0;
}

var indexer = new NewsIndexer(gemini?.Embedder, embCache, options.EmbeddingModel, usage, trace);
var descCache = new DescriptionCache(options.DescCachePath ?? league.DefaultDescCachePath);

var wfCtx = new NewsroomContext(league, options, espn, indexer, descCache, gemini, usage, ledger, trace);
var workflow = NewsroomWorkflow.Build(wfCtx, out var getMermaid);

if (options.VisualizeOnly)
{
  Console.WriteLine(getMermaid());
  return 0;
}

trace.Banner(league.DisplayName, options, hasFreeKey, hasPaidKey, gemini);

NewsroomRunResult? finalResult = null;
await using var run = await InProcessExecution.RunStreamingAsync(workflow, options);
await foreach (var evt in run.WatchStreamAsync())
{
  switch (evt)
  {
    case WorkflowOutputEvent output when output.Is<NewsroomRunResult>(out var res):
      finalResult = res;
      break;
    case ExecutorFailedEvent failed:
      trace.Warn($"Executor '{failed.ExecutorId}' failed: {failed.Data?.Message}");
      break;
    case WorkflowErrorEvent err:
      trace.Warn($"Workflow error: {err.Exception?.Message}");
      break;
  }
}

if (finalResult is null)
{
  trace.Warn("Workflow completed without producing a final result.");
  return 1;
}

await embCache.SaveAsync();
trace.BeforeAfterTable(finalResult.Games);
trace.RunSummary(finalResult, options);

return 0;

static void LoadDotEnv()
{
  // Check current directory and repo root (two levels up if run from src/EpgXmlAi)
  string[] candidates = [".env", Path.Combine("..", "..", ".env")];
  var path = candidates.FirstOrDefault(File.Exists);
  if (path is null) return;

  foreach (var line in File.ReadAllLines(path))
  {
    var trimmed = line.Trim();
    if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#')) continue;
    var eq = trimmed.IndexOf('=');
    if (eq <= 0) continue;
    var k = trimmed[..eq].Trim();
    var v = trimmed[(eq + 1)..].Trim().Trim('"', '\'');
    if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(k)))
      Environment.SetEnvironmentVariable(k, v);
  }
}

static bool TryParseArgs(string[] args, out RunOptions options, out bool isHelp)
{
  isHelp = false;
  var modelEnv = Environment.GetEnvironmentVariable("GEMINI_MODEL");
  var quickModelEnv = Environment.GetEnvironmentVariable("GEMINI_QUICK_MODEL");
  var deepModelEnv = Environment.GetEnvironmentVariable("GEMINI_DEEP_MODEL");
  var embEnv = Environment.GetEnvironmentVariable("GEMINI_EMBEDDING_MODEL");
  options = new RunOptions(
      ModelExplicitlySet: !string.IsNullOrWhiteSpace(modelEnv),
      GeminiModel: !string.IsNullOrWhiteSpace(modelEnv) ? modelEnv : RunOptions.DefaultFreeModel,
      QuickModel: !string.IsNullOrWhiteSpace(quickModelEnv) ? quickModelEnv : null,
      DeepModel: !string.IsNullOrWhiteSpace(deepModelEnv) ? deepModelEnv : null,
      EmbeddingModel: !string.IsNullOrWhiteSpace(embEnv) ? embEnv : "gemini-embedding-001");

  for (int i = 0; i < args.Length; i++)
  {
    switch (args[i])
    {
      case "--league" when i + 1 < args.Length:
        options = options with { League = args[++i] };
        break;
      case "--days-ahead" when i + 1 < args.Length && int.TryParse(args[++i], out var da):
        options = options with { DaysAhead = da };
        break;
      case "--days-back" when i + 1 < args.Length && int.TryParse(args[++i], out var db):
        options = options with { DaysBack = db };
        break;
      case "--deep-max" when i + 1 < args.Length && int.TryParse(args[++i], out var dm):
        options = options with { DeepMax = dm };
        break;
      case "--quick-max" when i + 1 < args.Length && int.TryParse(args[++i], out var qm):
        options = options with { QuickMax = qm };
        break;
      case "--output" when i + 1 < args.Length:
        options = options with { OutputPath = args[++i] };
        break;
      case "--desc-cache" when i + 1 < args.Length:
        options = options with { DescCachePath = args[++i] };
        break;
      case "--schedule-url" when i + 1 < args.Length:
        options = options with { UrlOverride = args[++i] };
        break;
      case "--model" when i + 1 < args.Length:
        options = options with { GeminiModel = args[++i], ModelExplicitlySet = true };
        break;
      case "--quick-model" when i + 1 < args.Length:
        options = options with { QuickModel = args[++i] };
        break;
      case "--deep-model" when i + 1 < args.Length:
        options = options with { DeepModel = args[++i] };
        break;
      case "--compare":
        options = options with
        {
          MidCompareModel = RunOptions.DefaultPaidMidModel,
          CompareModel = RunOptions.DefaultPaidDeepModel
        };
        break;
      case "--compare-mid" when i + 1 < args.Length:
        options = options with { MidCompareModel = args[++i] };
        break;
      case "--compare-model" when i + 1 < args.Length:
        options = options with { CompareModel = args[++i] };
        break;
      case "--gemini-key" when i + 1 < args.Length:
        options = options with { GeminiKey = args[++i] };
        break;
      case "--paid-key" when i + 1 < args.Length:
        options = options with { PaidGeminiKey = args[++i] };
        break;
      case "--free-only":
        options = options with { FreeOnly = true };
        break;
      case "--use-paid":
        options = options with { UsePaidForAll = true };
        break;
      case "--budget-usd" when i + 1 < args.Length && double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out var budget):
        options = options with { PrepaidBudgetUsd = budget };
        break;
      case "--delay-ms" when i + 1 < args.Length && int.TryParse(args[++i], out var ms):
        options = options with { MinCallIntervalMs = ms };
        break;
      case "--no-ai":
        options = options with { NoAi = true };
        break;
      case "--visualize":
        options = options with { VisualizeOnly = true };
        break;
      case "--ignore-cache":
        options = options with { IgnoreCache = true };
        break;
      case "-h" or "--help":
        PrintHelp();
        isHelp = true;
        return false;
      default:
        Console.Error.WriteLine($"Unknown or incomplete argument: {args[i]}");
        PrintHelp();
        return false;
    }
  }

  return true;
}

static void PrintHelp()
{
  Console.WriteLine("""
        Better Guide Data (epgxml-ai) — Agentic Sports EPG Newsroom

        Usage:
          dotnet run --project src/EpgXmlAi -- [options]

        Options:
          --league <nba|epl|laliga|seriea>  League to generate (default: nba)
          --days-ahead <n>        Days ahead to include (default: 3)
          --days-back <n>         Days back to include (default: 0)
          --deep-max <n>          Max games routed to Deep desk (default: 2)
          --quick-max <n>         Max games routed to Quick desk (default: 6)
          --model <id>            Tier 1 Fast-Free model for Producer triage (default: gemini-3.5-flash-lite)
          --quick-model <id>      Tier 2 Mid-Paid model for QuickDesk (auto-defaults to gemini-4-hydrogen w/ paid key)
          --deep-model <id>       Tier 3 Flagship-Paid model for DeepDesk (auto-defaults to gemini-4-neon w/ paid key)
          --compare               3-tier benchmark: Free 3.5 Lite vs. Paid Gemini 4 Hydrogen vs. Paid Gemini 4 Neon
          --compare-model <id>    Compare Free (--model) vs. Paid (<id>) (optionally pair with --compare-mid <id>)
          --free-only             Ignore GEMINI_PAID_API_KEY and run strictly $0.00 Free Tier everywhere
          --use-paid              Use GEMINI_PAID_API_KEY for all calls (gemini-4-hydrogen Fast/Quick + gemini-4-neon Deep)
          --budget-usd <amount>   Prepaid credit allotment for spend ledger tracking (default: 25.00)
          --delay-ms <n>          Min delay between Free-tier Gemini calls in ms (default: 2500)
          --output <path>         XMLTV output path
          --desc-cache <path>     Description cache path
          --schedule-url <url>    Override ESPN scoreboard URL
          --no-ai                 Run deterministically without Gemini calls
          --ignore-cache          Ignore cached descriptions (regenerate every description)
          --visualize             Print the WorkflowVisualizer Mermaid graph and exit
        """);
}
