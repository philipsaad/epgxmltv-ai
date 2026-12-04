using System.ComponentModel;
using System.Text;
using EpgXmlAi.Infrastructure;
using EpgXmlAi.Leagues;
using EpgXmlAi.Models;
using EpgXmlAi.Rag;
using Microsoft.Extensions.AI;

namespace EpgXmlAi.Tools;

public sealed class ProducerTools
{
  private readonly ILeagueProfile _league;
  private readonly IReadOnlyList<(GameEntry Game, GameMeta Meta, string Fingerprint)> _candidates;
  private readonly NewsIndexer _indexer;
  private readonly VectorIndex _index;
  private readonly NewsroomTrace _trace;
  private readonly int _deepMax;
  private readonly int _quickMax;

  private readonly Dictionary<string, GameAssignment> _assignments = new(StringComparer.Ordinal);
  private int _deepUsed;
  private int _quickUsed;

  public ProducerTools(
      ILeagueProfile league,
      IReadOnlyList<(GameEntry Game, GameMeta Meta, string Fingerprint)> candidates,
      NewsIndexer indexer,
      VectorIndex index,
      NewsroomTrace trace,
      int deepMax,
      int quickMax)
  {
    _league = league;
    _candidates = candidates;
    _indexer = indexer;
    _index = index;
    _trace = trace;
    _deepMax = deepMax;
    _quickMax = quickMax;
  }

  public IReadOnlyDictionary<string, GameAssignment> Assignments => _assignments;

  public IList<AITool> CreateTools() =>
  [
      AIFunctionFactory.Create(GetSlate, name: "get_slate"),
        AIFunctionFactory.Create(GetGameSignals, name: "get_game_signals"),
        AIFunctionFactory.Create(SearchNewsAsync, name: "search_news"),
        AIFunctionFactory.Create(GetBudget, name: "get_budget"),
        AIFunctionFactory.Create(AssignTier, name: "assign_tier"),
    ];

  [Description("Lists all upcoming games that need a desk tier assignment (Deep, Quick, or Template).")]
  public string GetSlate()
  {
    _trace.ToolCall("Producer", "get_slate", "");
    var sb = new StringBuilder();
    foreach (var (g, m, _) in _candidates)
    {
      var flags = new List<string>();
      if (m.IsPlayoff) flags.Add($"Playoff G{m.GameNumber}");
      if (m.IsElimination) flags.Add("ELIMINATION");
      if (m.IsMarquee) flags.Add("Marquee");
      var flagStr = flags.Count > 0 ? $" [{string.Join(", ", flags)}]" : "";
      sb.AppendLine($"- EventId={g.EventId} | {g.MatchupLabel} | AwayId={g.Away.Id} HomeId={g.Home.Id} | In {g.HoursUntilStart:F1}h | Stars={m.StarRating}/5{flagStr}");
    }
    var res = sb.Length > 0 ? sb.ToString().TrimEnd() : "No games need assignment.";
    _trace.ToolResult("get_slate", $"{_candidates.Count} candidate game(s)");
    return res;
  }

  [Description("Returns detailed matchup facts and signals for a specific ESPN eventId.")]
  public string GetGameSignals([Description("The ESPN event ID")] string eventId)
  {
    _trace.ToolCall("Producer", "get_game_signals", $"eventId={eventId}");
    var item = _candidates.FirstOrDefault(c => c.Game.EventId == eventId);
    if (item.Game is null) return $"Unknown eventId: {eventId}";
    var facts = _league.BuildFactSheet(item.Game, item.Meta);
    var res = $"{facts}\nHoursUntilStart: {item.Game.HoursUntilStart:F1}\nStarRating: {item.Meta.StarRating}/5\nMarquee: {item.Meta.IsMarquee}";
    _trace.ToolResult("get_game_signals", $"{item.Game.MatchupLabel}, stars={item.Meta.StarRating}, marquee={item.Meta.IsMarquee}");
    return res;
  }

  [Description("Searches the indexed ESPN news corpus (RAG) to see if a matchup has breaking storylines, injuries, trades, or rivalries.")]
  public async Task<string> SearchNewsAsync(
      [Description("Natural language query, e.g. team names or storyline keywords")] string query,
      [Description("Optional comma-separated ESPN team IDs to boost matching articles")] string? teamIdsCsv = null,
      CancellationToken ct = default)
  {
    _trace.ToolCall("Producer", "search_news", $"query=\"{query}\", teams={teamIdsCsv ?? "any"}");
    var teamIds = ParseTeamIds(teamIdsCsv);
    var hits = await _indexer.SearchAsync(_index, query, teamIds, topK: 3, ct);
    _trace.RagHits("Producer", query, hits);
    if (hits.Count == 0) return "No relevant recent news found.";

    var sb = new StringBuilder();
    foreach (var h in hits)
      sb.AppendLine($"- [score={h.FinalScore:F2}, {h.Chunk.PublishedUtc:MMM dd}] {h.Chunk.Headline}: {Trim(h.Chunk.Text, 240)}");
    return sb.ToString().TrimEnd();
  }

  [Description("Returns the remaining Deep and Quick desk budget slots for this run.")]
  public string GetBudget()
  {
    _trace.ToolCall("Producer", "get_budget", "");
    var res = $"Deep remaining: {Math.Max(0, _deepMax - _deepUsed)}/{_deepMax}; Quick remaining: {Math.Max(0, _quickMax - _quickUsed)}/{_quickMax}; Assigned so far: {_assignments.Count}/{_candidates.Count}";
    _trace.ToolResult("get_budget", res);
    return res;
  }

  [Description("Assigns a game to a production desk tier: Deep (full research + writer/editor loop), Quick (auto-RAG writer), or Template (deterministic fallback).")]
  public string AssignTier(
      [Description("The ESPN event ID")] string eventId,
      [Description("One of: Deep, Quick, Template")] string tier,
      [Description("Short editorial angle to guide the desk (1 sentence)")] string angle,
      [Description("Brief justification for choosing this tier")] string reason)
  {
    _trace.ToolCall("Producer", "assign_tier", $"eventId={eventId}, tier={tier}, reason=\"{reason}\"");
    var item = _candidates.FirstOrDefault(c => c.Game.EventId == eventId);
    if (item.Game is null) return $"ERROR: Unknown eventId '{eventId}'.";

    if (!Enum.TryParse<DeskTier>(tier, ignoreCase: true, out var parsed) || parsed == DeskTier.Reuse)
      return "ERROR: tier must be Deep, Quick, or Template.";

    _assignments.TryGetValue(eventId, out var prev);
    int effectiveDeep = _deepUsed - (prev?.Tier == DeskTier.Deep ? 1 : 0);
    int effectiveQuick = _quickUsed - (prev?.Tier == DeskTier.Quick ? 1 : 0);

    if (parsed == DeskTier.Deep && effectiveDeep >= _deepMax)
      return $"BUDGET_EXCEEDED: Deep budget is full ({_deepMax}/{_deepMax}). Assign Quick or Template instead.";
    if (parsed == DeskTier.Quick && effectiveQuick >= _quickMax)
      return $"BUDGET_EXCEEDED: Quick budget is full ({_quickMax}/{_quickMax}). Assign Template instead.";

    _deepUsed = effectiveDeep + (parsed == DeskTier.Deep ? 1 : 0);
    _quickUsed = effectiveQuick + (parsed == DeskTier.Quick ? 1 : 0);

    var assignment = new GameAssignment(item.Game, item.Meta, parsed, angle.Trim(), reason.Trim(), item.Fingerprint);
    _assignments[eventId] = assignment;
    _trace.Decision(assignment);
    return $"OK: Assigned {item.Game.MatchupLabel} to {parsed}. Remaining Deep={_deepMax - _deepUsed}, Quick={_quickMax - _quickUsed}.";
  }

  private static List<int>? ParseTeamIds(string? csv)
  {
    if (string.IsNullOrWhiteSpace(csv)) return null;
    var list = new List<int>();
    foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
      if (int.TryParse(part, out var id)) list.Add(id);
    return list.Count > 0 ? list : null;
  }

  private static string Trim(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}
