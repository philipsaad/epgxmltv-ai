using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using EpgXmlAi.Infrastructure;
using EpgXmlAi.Leagues;
using EpgXmlAi.Models;

namespace EpgXmlAi.Espn;

public sealed class EspnClient : IDisposable
{
  private readonly HttpClient _http;
  private readonly ILeagueProfile _league;
  private readonly NewsroomTrace _trace;

  private readonly ConcurrentDictionary<string, GameSummaryData> _summaryCache = new();
  private readonly ConcurrentDictionary<int, IReadOnlyList<RosterPlayer>> _rosterCache = new();
  private IReadOnlyList<StandingsEntry>? _standingsCache;

  public EspnClient(ILeagueProfile league, NewsroomTrace trace)
  {
    _league = league;
    _trace = trace;
    _http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
    _http.DefaultRequestHeaders.Add("User-Agent", $"{league.GeneratorName} dotnet-httpclient/1.1");
  }

  public async Task<IReadOnlyList<GameEntry>> FetchScheduleAsync(
      DateTimeOffset windowStart,
      DateTimeOffset windowEnd,
      string? urlOverride = null,
      CancellationToken ct = default)
  {
    var urls = new List<string>();
    if (!string.IsNullOrWhiteSpace(urlOverride))
    {
      urls.Add(urlOverride);
    }
    else
    {
      for (var d = windowStart.Date; d <= windowEnd.Date; d = d.AddDays(1))
        urls.Add($"{_league.ScoreboardUrl}?dates={d.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}&limit=1000");
    }

    var entries = new List<GameEntry>();
    var seenIds = new HashSet<string>();

    foreach (var url in urls)
    {
      var doc = await GetJsonAsync(url, ct);
      if (doc?["events"] is not JsonArray events) continue;

      foreach (var evt in events)
      {
        if (evt is null) continue;
        var id = (string?)evt["id"] ?? "";
        if (string.IsNullOrEmpty(id) || !seenIds.Add(id)) continue;

        var parsed = ParseGame(evt, windowStart, windowEnd);
        if (parsed is not null) entries.Add(parsed);
      }
    }

    return entries.OrderBy(e => e.StartUtc).ToList();
  }

  public async Task<IReadOnlyList<NewsArticle>> FetchNewsCorpusAsync(
      IEnumerable<int> teamIdsInSlate,
      CancellationToken ct = default)
  {
    var byId = new Dictionary<string, NewsArticle>();

    // 1. League-wide news
    await CollectNewsFromUrlAsync(_league.LeagueNewsUrl, null, byId, ct);

    // 2. Per-team news for teams in the slate (gives much richer coverage for smaller markets)
    var distinctTeams = teamIdsInSlate.Distinct().ToList();
    using var sem = new SemaphoreSlim(6);
    var tasks = distinctTeams.Select(async teamId =>
    {
      await sem.WaitAsync(ct);
      try
      {
        var url = string.Format(CultureInfo.InvariantCulture, _league.TeamNewsUrlTemplate, teamId);
        await CollectNewsFromUrlAsync(url, teamId, byId, ct);
      }
      finally
      {
        sem.Release();
      }
    });
    await Task.WhenAll(tasks);

    return byId.Values.OrderByDescending(a => a.PublishedUtc).ToList();
  }

  public async Task<GameSummaryData> FetchGameSummaryAsync(string eventId, CancellationToken ct = default)
  {
    if (_summaryCache.TryGetValue(eventId, out var cached)) return cached;

    var url = string.Format(CultureInfo.InvariantCulture, _league.SummaryUrlTemplate, Uri.EscapeDataString(eventId));
    var doc = await GetJsonAsync(url, ct);

    var injuries = new List<InjuryReport>();
    if (doc?["injuries"] is JsonArray injGroups)
    {
      foreach (var group in injGroups)
      {
        var teamName = (string?)group?["team"]?["displayName"] ?? "";
        if (group?["injuries"] is not JsonArray items) continue;
        foreach (var item in items.Take(8))
        {
          var player = (string?)item?["athlete"]?["displayName"] ?? "";
          var status = (string?)item?["status"] ?? "";
          var detail = (string?)item?["shortComment"] ?? (string?)item?["longComment"] ?? "";
          if (!string.IsNullOrWhiteSpace(player))
            injuries.Add(new InjuryReport(player, teamName, status, detail));
        }
      }
    }

    var notes = new List<string>();
    if (doc?["gameInfo"]?["attendance"] is JsonNode att)
      notes.Add($"Attendance: {att}");
    if (doc?["article"]?["headline"] is JsonNode artHead)
      notes.Add($"Preview: {(string?)artHead}");
    if (doc?["article"]?["description"] is JsonNode artDesc && !string.IsNullOrWhiteSpace((string?)artDesc))
      notes.Add((string)artDesc!);

    string? oddsSummary = null;
    if (doc?["pickcenter"] is JsonArray picks && picks.Count > 0)
    {
      var p = picks[0];
      var details = (string?)p?["details"];
      var ou = p?["overUnder"]?.ToString();
      if (!string.IsNullOrWhiteSpace(details))
        oddsSummary = string.IsNullOrWhiteSpace(ou) ? details : $"{details}, O/U {ou}";
    }

    var leaders = new List<string>();
    if (doc?["leaders"] is JsonArray leaderTeams)
    {
      foreach (var lt in leaderTeams)
      {
        var teamName = (string?)lt?["team"]?["displayName"] ?? "";
        if (lt?["leaders"] is not JsonArray cats) continue;
        foreach (var cat in cats.Take(3))
        {
          var catName = (string?)cat?["displayName"] ?? (string?)cat?["name"] ?? "";
          var top = cat?["leaders"]?[0];
          var athlete = (string?)top?["athlete"]?["displayName"];
          var val = (string?)top?["displayValue"];
          if (!string.IsNullOrWhiteSpace(athlete) && !string.IsNullOrWhiteSpace(val))
            leaders.Add($"{teamName} {catName}: {athlete} ({val})");
        }
      }
    }

    var result = new GameSummaryData(eventId, injuries, notes, oddsSummary, leaders);
    _summaryCache[eventId] = result;
    return result;
  }

  public async Task<IReadOnlyList<RosterPlayer>> FetchRosterAsync(int teamId, CancellationToken ct = default)
  {
    if (_rosterCache.TryGetValue(teamId, out var cached)) return cached;

    var url = string.Format(CultureInfo.InvariantCulture, _league.TeamRosterUrlTemplate, teamId);
    var doc = await GetJsonAsync(url, ct);

    var players = new List<RosterPlayer>();
    if (doc?["athletes"] is JsonArray athletes)
    {
      foreach (var entry in athletes)
      {
        // Some sports group athletes under position buckets with an "items" array; NBA/EPL can be flat or grouped.
        if (entry?["items"] is JsonArray grouped)
        {
          foreach (var a in grouped) AddAthlete(a, players);
        }
        else
        {
          AddAthlete(entry, players);
        }
      }
    }

    _rosterCache[teamId] = players;
    return players;
  }

  public async Task<IReadOnlyList<StandingsEntry>> FetchStandingsAsync(CancellationToken ct = default)
  {
    if (_standingsCache is not null) return _standingsCache;

    var doc = await GetJsonAsync(_league.StandingsUrl, ct);
    var list = new List<StandingsEntry>();

    if (doc?["children"] is JsonArray groups)
    {
      foreach (var g in groups)
      {
        var groupName = (string?)g?["name"] ?? _league.DisplayName;
        ParseStandingsEntries(g?["standings"]?["entries"] as JsonArray, groupName, list);
      }
    }
    else if (doc?["standings"]?["entries"] is JsonArray flat)
    {
      ParseStandingsEntries(flat, _league.DisplayName, list);
    }

    _standingsCache = list;
    return list;
  }

  public IReadOnlyCollection<string> GetAllFetchedRosterNames() =>
      _rosterCache.Values.SelectMany(r => r).Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

  private async Task CollectNewsFromUrlAsync(
      string url,
      int? explicitTeamId,
      Dictionary<string, NewsArticle> byId,
      CancellationToken ct)
  {
    var doc = await GetJsonAsync(url, ct);
    if (doc?["articles"] is not JsonArray articles) return;

    foreach (var a in articles)
    {
      if (a is null) continue;
      var headline = (string?)a["headline"] ?? "";
      if (string.IsNullOrWhiteSpace(headline)) continue;

      var id = a["dataSourceIdentifier"]?.ToString()
          ?? a["id"]?.ToString()
          ?? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(headline)))[..12].ToLowerInvariant();

      var desc = (string?)a["description"] ?? "";
      var story = (string?)a["story"] ?? "";
      var published = DateTimeOffset.TryParse((string?)a["published"], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt)
          ? dt
          : DateTimeOffset.UtcNow;
      var link = (string?)a["links"]?["web"]?["href"] ?? "";

      var teamIds = new HashSet<int>();
      if (explicitTeamId.HasValue) teamIds.Add(explicitTeamId.Value);

      var keywords = new List<string>();
      if (a["categories"] is JsonArray cats)
      {
        foreach (var c in cats)
        {
          var catDesc = (string?)c?["description"];
          if (!string.IsNullOrWhiteSpace(catDesc)) keywords.Add(catDesc);
          var tid = GetInt(c?["teamId"]);
          if (tid > 0) teamIds.Add(tid);
        }
      }

      lock (byId)
      {
        if (byId.TryGetValue(id, out var existing))
        {
          var mergedTeams = existing.TeamIds.Union(teamIds).ToList();
          byId[id] = existing with { TeamIds = mergedTeams };
        }
        else
        {
          byId[id] = new NewsArticle(id, headline, desc, story, published, link, teamIds.ToList(), keywords);
        }
      }
    }
  }

  private GameEntry? ParseGame(JsonNode game, DateTimeOffset windowStart, DateTimeOffset windowEnd)
  {
    var dtStr = (string?)game["date"];
    if (dtStr is null || !DateTimeOffset.TryParse(dtStr, null, DateTimeStyles.RoundtripKind, out var startUtc))
      return null;
    if (startUtc < windowStart || startUtc > windowEnd) return null;

    var competition = game["competitions"]?[0];
    var competitors = competition?["competitors"]?.AsArray();
    if (competition is null || competitors is null || competitors.Count < 2) return null;

    var homeProp = competitors.FirstOrDefault(c => (string?)c?["homeAway"] == "home");
    var awayProp = competitors.FirstOrDefault(c => (string?)c?["homeAway"] == "away");
    if (homeProp is null || awayProp is null) return null;

    int homeId = GetInt(homeProp["team"]?["id"]);
    int awayId = GetInt(awayProp["team"]?["id"]);
    if (!_league.AllTeams.TryGetValue(homeId, out var homeTeam)) return null;
    if (!_league.AllTeams.TryGetValue(awayId, out var awayTeam)) return null;

    var venue = competition["venue"];
    var status = competition["status"]?["type"];
    var seriesText = (string?)competition["series"]?["summary"] ?? "";
    var notes = competition["notes"]?.AsArray();
    var gameLabel = notes?.FirstOrDefault() is not null ? (string?)notes[0]?["headline"] ?? "" : "";

    int seriesGameNumber = 0;
    if (gameLabel.Contains(" - Game ", StringComparison.Ordinal))
    {
      var parts = gameLabel.Split(" - Game ", StringSplitOptions.None);
      if (parts.Length == 2 && int.TryParse(parts[1], out var gn)) seriesGameNumber = gn;
    }

    return new GameEntry(
        EventId: (string?)game["id"] ?? "",
        StartUtc: startUtc,
        Away: awayTeam,
        Home: homeTeam,
        AwayRecord: ParseRecord(awayProp),
        HomeRecord: ParseRecord(homeProp),
        VenueName: (string?)venue?["fullName"] ?? "",
        VenueCity: (string?)venue?["address"]?["city"] ?? "",
        VenueState: (string?)venue?["address"]?["state"] ?? "",
        SeriesText: seriesText,
        GameLabel: gameLabel,
        SeriesGameNumber: seriesGameNumber,
        GameStatus: (string?)status?["state"] == "post" ? 3 : 1,
        GameStatusText: (string?)status?["detail"] ?? "");
  }

  private static TeamRecord ParseRecord(JsonNode? team)
  {
    if (team is null) return new TeamRecord(0, 0);
    string recordStr = "";
    if (team["records"] is JsonArray records && records.Count > 0)
    {
      var overall = records.FirstOrDefault(r => (string?)r?["name"] == "overall" || (string?)r?["type"] == "total");
      recordStr = (string?)overall?["summary"] ?? "";
    }
    if (string.IsNullOrEmpty(recordStr)) recordStr = (string?)team["record"] ?? "0-0";

    var parts = recordStr.Split('-');
    if (parts.Length == 3
        && int.TryParse(parts[0], out var w3)
        && int.TryParse(parts[1], out var d3)
        && int.TryParse(parts[2], out var l3))
      return new TeamRecord(w3, l3, d3);

    if (parts.Length == 2
        && int.TryParse(parts[0], out var w2)
        && int.TryParse(parts[1], out var l2))
      return new TeamRecord(w2, l2);

    return new TeamRecord(0, 0);
  }

  private static void AddAthlete(JsonNode? a, List<RosterPlayer> players)
  {
    if (a is null) return;
    var name = (string?)a["fullName"] ?? (string?)a["displayName"] ?? "";
    if (string.IsNullOrWhiteSpace(name)) return;
    var pos = (string?)a["position"]?["abbreviation"] ?? "";
    var status = (string?)a["status"]?["name"] ?? "Active";
    players.Add(new RosterPlayer(name, pos, status));
  }

  private static void ParseStandingsEntries(JsonArray? entries, string groupName, List<StandingsEntry> output)
  {
    if (entries is null) return;
    int rank = 1;
    foreach (var e in entries)
    {
      var teamName = (string?)e?["team"]?["displayName"] ?? "";
      if (string.IsNullOrWhiteSpace(teamName)) continue;

      var stats = e?["stats"] as JsonArray;
      string Stat(string name) =>
          (string?)stats?.FirstOrDefault(s => (string?)s?["name"] == name)?["displayValue"] ?? "";

      var summary = Stat("overall");
      var pts = Stat("points");
      var gb = Stat("gamesBehind");
      var streak = Stat("streak");

      var parts = new List<string>();
      if (!string.IsNullOrEmpty(summary)) parts.Add(summary);
      if (!string.IsNullOrEmpty(pts)) parts.Add($"{pts} pts");
      if (!string.IsNullOrEmpty(gb) && gb != "-") parts.Add($"GB {gb}");
      if (!string.IsNullOrEmpty(streak)) parts.Add($"Streak {streak}");

      output.Add(new StandingsEntry(teamName, rank++, groupName, string.Join(", ", parts)));
    }
  }

  private async Task<JsonNode?> GetJsonAsync(string url, CancellationToken ct)
  {
    const int maxAttempts = 2;
    for (int attempt = 1; attempt <= maxAttempts; attempt++)
    {
      try
      {
        await using var stream = await _http.GetStreamAsync(url, ct);
        return await JsonNode.ParseAsync(stream, cancellationToken: ct);
      }
      catch (Exception ex) when (attempt < maxAttempts && !ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException)
      {
        _trace.Warn($"ESPN transient error ({ex.Message}); retrying in 1s (attempt {attempt}/{maxAttempts})");
        await Task.Delay(TimeSpan.FromSeconds(1), ct);
      }
      catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
      {
        _trace.Warn($"ESPN fetch failed ({url}): {ex.Message}");
        return null;
      }
    }
    return null;
  }

  private static int GetInt(JsonNode? node)
  {
    if (node is null) return 0;
    var val = node.AsValue();
    if (val.TryGetValue<int>(out var i)) return i;
    if (val.TryGetValue<string>(out var s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var si))
      return si;
    return 0;
  }

  public void Dispose() => _http.Dispose();
}
