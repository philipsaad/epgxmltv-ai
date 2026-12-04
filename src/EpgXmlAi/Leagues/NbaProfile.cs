using System.Text;
using EpgXmlAi.Models;

namespace EpgXmlAi.Leagues;

public sealed class NbaProfile : ILeagueProfile
{
  public string Key => "nba";
  public string DisplayName => "NBA";
  public string SportName => "Basketball";
  public string GeneratorName => "epgxmltv-ai-nba/1.0";
  public string LeagueLogoUrl => "https://a.espncdn.com/i/teamlogos/leagues/500-dark/nba.png";
  public string DefaultOutputPath => "output/nba-agentic.xml";
  public string DefaultDescCachePath => "cache/nba-agentic-descriptions.json";
  public string DefaultReportPath => "output/nba-agentic-report.md";
  public string ScoreboardUrl => "https://site.web.api.espn.com/apis/site/v2/sports/basketball/nba/scoreboard";
  public string LeagueNewsUrl => "https://site.api.espn.com/apis/site/v2/sports/basketball/nba/news?limit=50";
  public string StandingsUrl => "https://site.web.api.espn.com/apis/v2/sports/basketball/nba/standings";
  public string SummaryUrlTemplate => "https://site.web.api.espn.com/apis/site/v2/sports/basketball/nba/summary?event={0}";
  public string TeamNewsUrlTemplate => "https://site.api.espn.com/apis/site/v2/sports/basketball/nba/news?team={0}&limit=10";
  public string TeamRosterUrlTemplate => "https://site.api.espn.com/apis/site/v2/sports/basketball/nba/teams/{0}/roster";

  public IReadOnlyDictionary<int, TeamInfo> AllTeams { get; } = new Dictionary<int, TeamInfo>
  {
    [1] = new(1, "NBA-AtlantaHawks.us", "Atlanta Hawks", "https://a.espncdn.com/i/teamlogos/nba/500-dark/atl.png"),
    [2] = new(2, "NBA-BostonCeltics.us", "Boston Celtics", "https://a.espncdn.com/i/teamlogos/nba/500-dark/bos.png"),
    [17] = new(17, "NBA-BrooklynNets.us", "Brooklyn Nets", "https://a.espncdn.com/i/teamlogos/nba/500-dark/bkn.png"),
    [30] = new(30, "NBA-CharlotteHornets.us", "Charlotte Hornets", "https://a.espncdn.com/i/teamlogos/nba/500-dark/cha.png"),
    [4] = new(4, "NBA-ChicagoBulls.us", "Chicago Bulls", "https://a.espncdn.com/i/teamlogos/nba/500-dark/chi.png"),
    [5] = new(5, "NBA-ClevelandCavaliers.us", "Cleveland Cavaliers", "https://a.espncdn.com/i/teamlogos/nba/500-dark/cle.png"),
    [6] = new(6, "NBA-DallasMavericks.us", "Dallas Mavericks", "https://a.espncdn.com/i/teamlogos/nba/500-dark/dal.png"),
    [7] = new(7, "NBA-DenverNuggets.us", "Denver Nuggets", "https://a.espncdn.com/i/teamlogos/nba/500-dark/den.png"),
    [8] = new(8, "NBA-DetroitPistons.us", "Detroit Pistons", "https://a.espncdn.com/i/teamlogos/nba/500-dark/det.png"),
    [9] = new(9, "NBA-GoldenStateWarriors.us", "Golden State Warriors", "https://a.espncdn.com/i/teamlogos/nba/500-dark/gs.png"),
    [10] = new(10, "NBA-HoustonRockets.us", "Houston Rockets", "https://a.espncdn.com/i/teamlogos/nba/500-dark/hou.png"),
    [11] = new(11, "NBA-IndianaPacers.us", "Indiana Pacers", "https://a.espncdn.com/i/teamlogos/nba/500-dark/ind.png"),
    [12] = new(12, "NBA-LAClippers.us", "LA Clippers", "https://a.espncdn.com/i/teamlogos/nba/500-dark/lac.png"),
    [13] = new(13, "NBA-LosAngelesLakers.us", "Los Angeles Lakers", "https://a.espncdn.com/i/teamlogos/nba/500-dark/lal.png"),
    [29] = new(29, "NBA-MemphisGrizzlies.us", "Memphis Grizzlies", "https://a.espncdn.com/i/teamlogos/nba/500-dark/mem.png"),
    [14] = new(14, "NBA-MiamiHeat.us", "Miami Heat", "https://a.espncdn.com/i/teamlogos/nba/500-dark/mia.png"),
    [15] = new(15, "NBA-MilwaukeeBucks.us", "Milwaukee Bucks", "https://a.espncdn.com/i/teamlogos/nba/500-dark/mil.png"),
    [16] = new(16, "NBA-MinnesotaTimberwolves.us", "Minnesota Timberwolves", "https://a.espncdn.com/i/teamlogos/nba/500-dark/min.png"),
    [3] = new(3, "NBA-NewOrleansPelicans.us", "New Orleans Pelicans", "https://a.espncdn.com/i/teamlogos/nba/500-dark/no.png"),
    [18] = new(18, "NBA-NewYorkKnicks.us", "New York Knicks", "https://a.espncdn.com/i/teamlogos/nba/500-dark/ny.png"),
    [25] = new(25, "NBA-OklahomaCityThunder.us", "Oklahoma City Thunder", "https://a.espncdn.com/i/teamlogos/nba/500-dark/okc.png"),
    [19] = new(19, "NBA-OrlandoMagic.us", "Orlando Magic", "https://a.espncdn.com/i/teamlogos/nba/500-dark/orl.png"),
    [20] = new(20, "NBA-Philadelphia76ers.us", "Philadelphia 76ers", "https://a.espncdn.com/i/teamlogos/nba/500-dark/phi.png"),
    [21] = new(21, "NBA-PhoenixSuns.us", "Phoenix Suns", "https://a.espncdn.com/i/teamlogos/nba/500-dark/phx.png"),
    [22] = new(22, "NBA-PortlandTrailBlazers.us", "Portland Trail Blazers", "https://a.espncdn.com/i/teamlogos/nba/500-dark/por.png"),
    [23] = new(23, "NBA-SacramentoKings.us", "Sacramento Kings", "https://a.espncdn.com/i/teamlogos/nba/500-dark/sac.png"),
    [24] = new(24, "NBA-SanAntonioSpurs.us", "San Antonio Spurs", "https://a.espncdn.com/i/teamlogos/nba/500-dark/sa.png"),
    [28] = new(28, "NBA-TorontoRaptors.us", "Toronto Raptors", "https://a.espncdn.com/i/teamlogos/nba/500-dark/tor.png", "CA"),
    [26] = new(26, "NBA-UtahJazz.us", "Utah Jazz", "https://a.espncdn.com/i/teamlogos/nba/500-dark/utah.png"),
    [27] = new(27, "NBA-WashingtonWizards.us", "Washington Wizards", "https://a.espncdn.com/i/teamlogos/nba/500-dark/wsh.png"),
  };

  public GameMeta DeriveGameMeta(GameEntry e)
  {
    bool isNbaCup = e.GameLabel.Contains("NBA Cup", StringComparison.OrdinalIgnoreCase);
    bool isCupKnockout = isNbaCup && (
        e.GameLabel.Contains("Quarter", StringComparison.OrdinalIgnoreCase)
        || e.GameLabel.Contains("Semifinal", StringComparison.OrdinalIgnoreCase)
        || e.GameLabel.Contains("Championship", StringComparison.OrdinalIgnoreCase)
        || e.GameLabel.Contains("Final", StringComparison.OrdinalIgnoreCase));

    var round = isNbaCup ? PlayoffRound.RegularSeason : ParseRound(e.GameLabel);
    bool isPlayoff = !isNbaCup && (round != PlayoffRound.RegularSeason
        || e.SeriesGameNumber > 0
        || !string.IsNullOrEmpty(e.SeriesText));

    int gameNumber = isPlayoff ? ResolveSeriesGameNumber(e) : 0;
    bool isElim = isPlayoff && IsEliminationGame(e, gameNumber);
    bool isCompetitiveSeries = isPlayoff
        && gameNumber >= 5
        && Math.Abs(e.AwayRecord.Wins - e.HomeRecord.Wins) <= 1;

    int stars = isCupKnockout
        ? 4
        : round switch
        {
          PlayoffRound.RegularSeason => isNbaCup ? 3 : 2,
          PlayoffRound.FirstRound or PlayoffRound.ConferenceSemifinals => 3,
          PlayoffRound.ConferenceFinals or PlayoffRound.Finals => 4,
          _ => 2
        };
    stars = Math.Min(5, stars + (isCompetitiveSeries ? 1 : 0));

    // Regular-season marquee heuristic: both winning records or NBA Cup knockout
    bool bothWinning = !isPlayoff
        && e.AwayRecord.Wins >= e.AwayRecord.Losses && e.AwayRecord.HasGames
        && e.HomeRecord.Wins >= e.HomeRecord.Losses && e.HomeRecord.HasGames;
    if (isCupKnockout && bothWinning) stars = 5;
    bool isMarquee = isPlayoff || isElim || isCupKnockout || bothWinning;

    return new GameMeta(
        IsPlayoff: isPlayoff,
        Round: round,
        GameNumber: gameNumber,
        IsElimination: isElim,
        IsPremiere: isPlayoff && gameNumber == 1,
        IsMarquee: isMarquee,
        StarRating: stars);
  }

  public string BuildTemplateDescription(GameEntry e, GameMeta meta)
  {
    var sb = new StringBuilder();

    if (meta.IsElimination) sb.Append("Elimination game. ");
    if (!string.IsNullOrEmpty(e.GameLabel)) sb.Append(e.GameLabel);
    else if (meta.IsPlayoff) sb.Append("NBA Playoffs");
    else sb.Append("NBA");
    sb.Append(". ");

    if (meta.IsPlayoff && !string.IsNullOrEmpty(e.SeriesText))
    {
      sb.Append(e.SeriesText).Append(". ");
    }

    if (meta.IsPlayoff && e.AwayRecord.Seed > 0) sb.Append($"#{e.AwayRecord.Seed} ");
    sb.Append($"{e.Away.DisplayName} ({e.AwayRecord.FormatWinLoss()}) visit ");
    if (meta.IsPlayoff && e.HomeRecord.Seed > 0) sb.Append($"#{e.HomeRecord.Seed} ");
    sb.Append($"{e.Home.DisplayName} ({e.HomeRecord.FormatWinLoss()})");

    if (!string.IsNullOrEmpty(e.VenueName))
    {
      sb.Append($" at {e.VenueName}");
      if (!string.IsNullOrEmpty(e.VenueCity))
      {
        sb.Append($" in {e.VenueCity}");
        if (!string.IsNullOrEmpty(e.VenueState))
          sb.Append($", {e.VenueState}");
      }
    }

    sb.Append('.');
    return sb.ToString();
  }

  public string BuildFactSheet(GameEntry e, GameMeta meta)
  {
    bool includeRecords = !meta.IsPlayoff;
    var sb = new StringBuilder();
    sb.AppendLine("Sport: Basketball");
    sb.AppendLine(meta.IsPlayoff ? "Competition: NBA Playoffs" : "Competition: NBA regular season");
    if (!string.IsNullOrEmpty(e.GameLabel)) sb.AppendLine($"Round: {e.GameLabel}");
    if (meta.IsPlayoff && meta.GameNumber > 0) sb.AppendLine($"Series game number: {meta.GameNumber}");
    if (meta.IsPlayoff && !string.IsNullOrEmpty(e.SeriesText)) sb.AppendLine($"Series status: {e.SeriesText}");
    if (meta.IsElimination) sb.AppendLine("Stakes: potential elimination game");
    sb.AppendLine($"Home team: {e.Home.DisplayName} (TeamId: {e.Home.Id})");
    if (includeRecords && e.HomeRecord.HasGames) sb.AppendLine($"Home team record (W-L): {e.HomeRecord.FormatWinLoss()}");
    sb.AppendLine($"Away team: {e.Away.DisplayName} (TeamId: {e.Away.Id})");
    if (includeRecords && e.AwayRecord.HasGames) sb.AppendLine($"Away team record (W-L): {e.AwayRecord.FormatWinLoss()}");
    if (!string.IsNullOrEmpty(e.VenueName))
    {
      var loc = string.Join(", ", new[] { e.VenueCity, e.VenueState }.Where(s => !string.IsNullOrEmpty(s)));
      sb.AppendLine($"Venue: {e.VenueName}{(loc.Length > 0 ? $", {loc}" : "")}");
    }
    return sb.ToString().TrimEnd();
  }

  public IEnumerable<ProgrammeInfo> DeriveProgrammePair(GameEntry e, GameMeta meta, string description)
  {
    string matchup = $"{e.Away.DisplayName} @ {e.Home.DisplayName}";
    string? subTitle = meta.IsPlayoff ? $"{matchup} - Game {meta.GameNumber}" : matchup;
    string? episodeNum = meta.IsPlayoff ? $"Game {meta.GameNumber}" : null;
    int length = meta.Round switch
    {
      PlayoffRound.RegularSeason => 150,
      PlayoffRound.FirstRound or PlayoffRound.ConferenceSemifinals => 180,
      PlayoffRound.ConferenceFinals or PlayoffRound.Finals => 210,
      _ => 150
    };

    List<string> categories = ["Live", "New", "Sports", "Sports event", "Basketball", "NBA", "HD"];
    if (meta.IsPlayoff) categories.Add("Playoffs");
    if (!string.IsNullOrEmpty(e.GameLabel)) categories.Add(e.GameLabel);

    List<string> keywords = [e.Away.DisplayName, e.Home.DisplayName];
    if (!string.IsNullOrEmpty(e.VenueName)) keywords.Add(e.VenueName);
    if (!string.IsNullOrEmpty(e.VenueCity)) keywords.Add(e.VenueCity);
    if (!string.IsNullOrEmpty(e.GameLabel)) keywords.Add(e.GameLabel);

    var stopUtc = e.StartUtc.AddMinutes(length);
    var template = new ProgrammeInfo(
        "", e.StartUtc, stopUtc,
        "NBA Basketball", subTitle, description, categories, keywords,
        length, episodeNum, meta.StarRating, meta.IsPremiere, IsNew: true,
        Country: e.Home.Country);

    yield return template with { ChannelId = e.Away.ChannelId };
    yield return template with { ChannelId = e.Home.ChannelId };
  }

  private static PlayoffRound ParseRound(string gameLabel) => gameLabel switch
  {
    var s when s.Contains("First Round") => PlayoffRound.FirstRound,
    var s when s.Contains("Semifinals") => PlayoffRound.ConferenceSemifinals,
    var s when s.Contains("Conference Finals") || s.Contains("Conf. Finals") => PlayoffRound.ConferenceFinals,
    var s when s.Contains("Finals") => PlayoffRound.Finals,
    _ => PlayoffRound.RegularSeason
  };

  private static int ResolveSeriesGameNumber(GameEntry e)
  {
    if (e.SeriesGameNumber > 0) return e.SeriesGameNumber;
    int completed = e.AwayRecord.Wins + e.HomeRecord.Wins;
    if (completed <= 0) return 1;
    bool isFinal = e.GameStatus == 3 || string.Equals(e.GameStatusText, "Final", StringComparison.OrdinalIgnoreCase);
    return isFinal ? completed : completed + 1;
  }

  private static bool IsEliminationGame(GameEntry e, int gameNumber)
  {
    if (gameNumber < 4) return false;
    int leadingWins = Math.Max(e.AwayRecord.Wins, e.HomeRecord.Wins);
    bool isFinal = e.GameStatus == 3 || string.Equals(e.GameStatusText, "Final", StringComparison.OrdinalIgnoreCase);
    return isFinal ? leadingWins >= 4 : leadingWins == 3;
  }
}
