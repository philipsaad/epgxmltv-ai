using System.ComponentModel;
using System.Text;
using EpgXmlAi.Espn;
using EpgXmlAi.Infrastructure;
using EpgXmlAi.Models;
using EpgXmlAi.Rag;
using Microsoft.Extensions.AI;

namespace EpgXmlAi.Tools;

public sealed class ResearchTools
{
  private readonly EspnClient _espn;
  private readonly NewsIndexer _indexer;
  private readonly VectorIndex _index;
  private readonly NewsroomTrace _trace;
  private readonly string _agentName;

  private readonly List<string> _toolsUsed = [];
  private readonly HashSet<string> _verifiedPeople = new(StringComparer.OrdinalIgnoreCase);

  public ResearchTools(
      EspnClient espn,
      NewsIndexer indexer,
      VectorIndex index,
      NewsroomTrace trace,
      string agentName = "Researcher")
  {
    _espn = espn;
    _indexer = indexer;
    _index = index;
    _trace = trace;
    _agentName = agentName;
  }

  public IReadOnlyList<string> ToolsUsed => _toolsUsed;
  public IReadOnlySet<string> VerifiedPeople => _verifiedPeople;

  public IList<AITool> CreateTools() =>
  [
      AIFunctionFactory.Create(SearchNewsAsync, name: "search_news"),
        AIFunctionFactory.Create(GetGameSummaryAsync, name: "get_game_summary"),
        AIFunctionFactory.Create(GetRosterAsync, name: "get_roster"),
        AIFunctionFactory.Create(GetStandingsAsync, name: "get_standings"),
    ];

  [Description("Searches the indexed ESPN news corpus (RAG) for recent storylines, trades, streaks, and breaking news.")]
  public async Task<string> SearchNewsAsync(
      [Description("Search query describing the matchup or storyline")] string query,
      [Description("Optional comma-separated ESPN team IDs to prioritize")] string? teamIdsCsv = null,
      CancellationToken ct = default)
  {
    _toolsUsed.Add("search_news");
    _trace.ToolCall(_agentName, "search_news", $"query=\"{query}\", teams={teamIdsCsv ?? "any"}");
    var teamIds = ParseTeamIds(teamIdsCsv);
    var hits = await _indexer.SearchAsync(_index, query, teamIds, topK: 4, ct);
    _trace.RagHits(_agentName, query, hits);

    if (hits.Count == 0) return "No relevant news articles found.";

    var sb = new StringBuilder();
    foreach (var h in hits)
    {
      sb.AppendLine($"### {h.Chunk.Headline} ({h.Chunk.PublishedUtc:MMM dd, yyyy}, score={h.FinalScore:F2})");
      sb.AppendLine(h.Chunk.Text);
      sb.AppendLine();
    }
    return sb.ToString().TrimEnd();
  }

  [Description("Fetches the live ESPN game summary: injury reports, team statistical leaders, betting odds, and preview notes.")]
  public async Task<string> GetGameSummaryAsync(
      [Description("The ESPN event ID")] string eventId,
      CancellationToken ct = default)
  {
    _toolsUsed.Add("get_game_summary");
    _trace.ToolCall(_agentName, "get_game_summary", $"eventId={eventId}");
    GameSummaryData data;
    try
    {
      data = await _espn.FetchGameSummaryAsync(eventId, ct);
    }
    catch (Exception ex)
    {
      _trace.Warn($"Tool get_game_summary error for {eventId}: {ex.Message}");
      return $"TOOL_ERROR: Could not fetch ESPN game summary for event {eventId} ({ex.Message}). Continue with other tools.";
    }

    var sb = new StringBuilder();
    if (data.Injuries.Count > 0)
    {
      sb.AppendLine("Injuries:");
      foreach (var inj in data.Injuries)
      {
        _verifiedPeople.Add(inj.PlayerName);
        sb.AppendLine($"- {inj.TeamName}: {inj.PlayerName} ({inj.Status}){(string.IsNullOrWhiteSpace(inj.Detail) ? "" : $" — {inj.Detail}")}");
      }
    }
    if (data.Leaders.Count > 0)
    {
      sb.AppendLine("Team Leaders:");
      foreach (var l in data.Leaders) sb.AppendLine($"- {l}");
    }
    if (!string.IsNullOrWhiteSpace(data.OddsSummary))
      sb.AppendLine($"Odds: {data.OddsSummary}");
    if (data.KeyNotes.Count > 0)
    {
      sb.AppendLine("Notes:");
      foreach (var n in data.KeyNotes) sb.AppendLine($"- {n}");
    }

    var text = sb.Length > 0 ? sb.ToString().TrimEnd() : "No additional summary details available.";
    _trace.ToolResult("get_game_summary", $"{data.Injuries.Count} injury item(s), {data.Leaders.Count} leader(s), odds={data.OddsSummary ?? "n/a"}");
    return text;
  }

  [Description("Fetches the current official ESPN roster for a team ID. Always call this before naming any player so their team affiliation is verified.")]
  public async Task<string> GetRosterAsync(
      [Description("The numeric ESPN team ID")] int teamId,
      CancellationToken ct = default)
  {
    _toolsUsed.Add($"get_roster({teamId})");
    _trace.ToolCall(_agentName, "get_roster", $"teamId={teamId}");
    IReadOnlyList<RosterPlayer> roster;
    try
    {
      roster = await _espn.FetchRosterAsync(teamId, ct);
    }
    catch (Exception ex)
    {
      _trace.Warn($"Tool get_roster error for team {teamId}: {ex.Message}");
      return $"TOOL_ERROR: Could not fetch roster for team {teamId} ({ex.Message}). Do not name unverified players.";
    }

    foreach (var p in roster) _verifiedPeople.Add(p.Name);

    var summary = string.Join(", ", roster.Take(28).Select(p => string.IsNullOrEmpty(p.Position) ? p.Name : $"{p.Name} ({p.Position})"));
    _trace.ToolResult("get_roster", $"{roster.Count} player(s) verified for team {teamId}");
    return roster.Count > 0
        ? $"Verified active roster for team {teamId} ({roster.Count} players): {summary}"
        : $"No roster data returned for team {teamId}.";
  }

  [Description("Fetches current league standings to check playoff race, seeding, top-four, or relegation stakes.")]
  public async Task<string> GetStandingsAsync(
      [Description("Optional comma-separated team names to filter the standings")] string? teamFilterCsv = null,
      CancellationToken ct = default)
  {
    _toolsUsed.Add("get_standings");
    _trace.ToolCall(_agentName, "get_standings", $"filter={teamFilterCsv ?? "all"}");
    IReadOnlyList<StandingsEntry> standings;
    try
    {
      standings = await _espn.FetchStandingsAsync(ct);
    }
    catch (Exception ex)
    {
      _trace.Warn($"Tool get_standings error: {ex.Message}");
      return $"TOOL_ERROR: Could not fetch standings ({ex.Message}). Continue with other facts.";
    }

    IEnumerable<StandingsEntry> filtered = standings;
    if (!string.IsNullOrWhiteSpace(teamFilterCsv))
    {
      var terms = teamFilterCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
      var matches = standings.Where(s => terms.Any(t => s.TeamName.Contains(t, StringComparison.OrdinalIgnoreCase))).ToList();
      if (matches.Count > 0) filtered = matches;
    }

    var list = filtered.Take(20).ToList();
    var sb = new StringBuilder();
    foreach (var s in list)
      sb.AppendLine($"- [{s.ConferenceOrGroup} #{s.Rank}] {s.TeamName}: {s.Summary}");

    _trace.ToolResult("get_standings", $"{list.Count} standings row(s)");
    return sb.Length > 0 ? sb.ToString().TrimEnd() : "No standings available.";
  }

  private static List<int>? ParseTeamIds(string? csv)
  {
    if (string.IsNullOrWhiteSpace(csv)) return null;
    var list = new List<int>();
    foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
      if (int.TryParse(part, out var id)) list.Add(id);
    return list.Count > 0 ? list : null;
  }
}
