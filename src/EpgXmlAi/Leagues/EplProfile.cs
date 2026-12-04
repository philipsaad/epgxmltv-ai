using System.Text;
using EpgXmlAi.Models;

namespace EpgXmlAi.Leagues;

public sealed class EplProfile : ILeagueProfile
{
  private static readonly HashSet<int> BigSixIds = [359, 363, 364, 382, 360, 367];

  public string Key => "epl";
  public string DisplayName => "Premier League";
  public string SportName => "Soccer";
  public string GeneratorName => "epgxmltv-ai-epl/1.0";
  public string LeagueLogoUrl => "https://a.espncdn.com/i/leaguelogos/soccer/500-dark/23.png";
  public string DefaultOutputPath => "output/epl-agentic.xml";
  public string DefaultDescCachePath => "cache/epl-agentic-descriptions.json";
  public string DefaultReportPath => "output/epl-agentic-report.md";
  public string ScoreboardUrl => "https://site.web.api.espn.com/apis/site/v2/sports/soccer/eng.1/scoreboard";
  public string LeagueNewsUrl => "https://site.api.espn.com/apis/site/v2/sports/soccer/eng.1/news?limit=50";
  public string StandingsUrl => "https://site.web.api.espn.com/apis/v2/sports/soccer/eng.1/standings";
  public string SummaryUrlTemplate => "https://site.web.api.espn.com/apis/site/v2/sports/soccer/eng.1/summary?event={0}";
  public string TeamNewsUrlTemplate => "https://site.api.espn.com/apis/site/v2/sports/soccer/eng.1/news?team={0}&limit=10";
  public string TeamRosterUrlTemplate => "https://site.api.espn.com/apis/site/v2/sports/soccer/eng.1/teams/{0}/roster";

  public IReadOnlyDictionary<int, TeamInfo> AllTeams { get; } = new Dictionary<int, TeamInfo>
  {
    [359] = new(359, "EPL-Arsenal.gb", "Arsenal", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/359.png", "GB"),
    [362] = new(362, "EPL-AstonVilla.gb", "Aston Villa", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/362.png", "GB"),
    [349] = new(349, "EPL-Bournemouth.gb", "AFC Bournemouth", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/349.png", "GB"),
    [337] = new(337, "EPL-Brentford.gb", "Brentford", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/337.png", "GB"),
    [331] = new(331, "EPL-Brighton.gb", "Brighton & Hove Albion", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/331.png", "GB"),
    [388] = new(388, "EPL-CoventryCity.gb", "Coventry City", "https://a.espncdn.com/i/teamlogos/soccer/500/388.png", "GB"),
    [363] = new(363, "EPL-Chelsea.gb", "Chelsea", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/363.png", "GB"),
    [384] = new(384, "EPL-CrystalPalace.gb", "Crystal Palace", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/384.png", "GB"),
    [368] = new(368, "EPL-Everton.gb", "Everton", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/368.png", "GB"),
    [370] = new(370, "EPL-Fulham.gb", "Fulham", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/370.png", "GB"),
    [306] = new(306, "EPL-HullCity.gb", "Hull City", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/306.png", "GB"),
    [373] = new(373, "EPL-IpswichTown.gb", "Ipswich Town", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/373.png", "GB"),
    [357] = new(357, "EPL-LeedsUnited.gb", "Leeds United", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/357.png", "GB"),
    [364] = new(364, "EPL-Liverpool.gb", "Liverpool", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/364.png", "GB"),
    [382] = new(382, "EPL-ManchesterCity.gb", "Manchester City", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/382.png", "GB"),
    [360] = new(360, "EPL-ManchesterUnited.gb", "Manchester United", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/360.png", "GB"),
    [361] = new(361, "EPL-NewcastleUnited.gb", "Newcastle United", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/361.png", "GB"),
    [393] = new(393, "EPL-NottinghamForest.gb", "Nottingham Forest", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/393.png", "GB"),
    [366] = new(366, "EPL-Sunderland.gb", "Sunderland", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/366.png", "GB"),
    [367] = new(367, "EPL-TottenhamHotspur.gb", "Tottenham Hotspur", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/367.png", "GB"),
  };

  public GameMeta DeriveGameMeta(GameEntry e)
  {
    bool awayBig = BigSixIds.Contains(e.Away.Id);
    bool homeBig = BigSixIds.Contains(e.Home.Id);
    bool clash = awayBig && homeBig;
    int stars = clash ? 5 : (awayBig || homeBig ? 4 : 3);

    return new GameMeta(
        IsPlayoff: false,
        Round: PlayoffRound.RegularSeason,
        GameNumber: 0,
        IsElimination: false,
        IsPremiere: false,
        IsMarquee: clash || awayBig || homeBig,
        StarRating: stars);
  }

  public string BuildTemplateDescription(GameEntry e, GameMeta meta)
  {
    var sb = new StringBuilder();
    sb.Append(!string.IsNullOrEmpty(e.GameLabel) ? $"{e.GameLabel}. " : "Premier League. ");
    sb.Append($"{e.Away.DisplayName} ({e.AwayRecord.FormatWinDrawLoss()}) visit {e.Home.DisplayName} ({e.HomeRecord.FormatWinDrawLoss()})");
    if (!string.IsNullOrEmpty(e.VenueName))
    {
      sb.Append($" at {e.VenueName}");
      if (!string.IsNullOrEmpty(e.VenueCity)) sb.Append($" in {e.VenueCity}");
    }
    sb.Append('.');
    return sb.ToString();
  }

  public string BuildFactSheet(GameEntry e, GameMeta meta)
  {
    var sb = new StringBuilder();
    sb.AppendLine("Sport: Soccer");
    sb.AppendLine("Competition: English Premier League");
    if (!string.IsNullOrEmpty(e.GameLabel)) sb.AppendLine($"Matchweek: {e.GameLabel}");
    if (meta.StarRating == 5) sb.AppendLine("Prestige: Big Six clash");
    sb.AppendLine($"Home team: {e.Home.DisplayName} (TeamId: {e.Home.Id})");
    if (e.HomeRecord.HasGames) sb.AppendLine($"Home team record (W-D-L): {e.HomeRecord.FormatWinDrawLoss()}");
    sb.AppendLine($"Away team: {e.Away.DisplayName} (TeamId: {e.Away.Id})");
    if (e.AwayRecord.HasGames) sb.AppendLine($"Away team record (W-D-L): {e.AwayRecord.FormatWinDrawLoss()}");
    if (!string.IsNullOrEmpty(e.VenueName))
    {
      var loc = string.IsNullOrEmpty(e.VenueCity) ? "" : $", {e.VenueCity}";
      sb.AppendLine($"Stadium: {e.VenueName}{loc}");
    }
    return sb.ToString().TrimEnd();
  }

  public IEnumerable<ProgrammeInfo> DeriveProgrammePair(GameEntry e, GameMeta meta, string description)
  {
    string matchup = $"{e.Away.DisplayName} vs {e.Home.DisplayName}";
    string? episodeNum = string.IsNullOrEmpty(e.GameLabel) ? null : e.GameLabel;
    const int length = 130;

    List<string> categories = ["Live", "New", "Sports", "Sports event", "Soccer", "Football", "Premier League", "HD"];
    if (!string.IsNullOrEmpty(e.GameLabel)) categories.Add(e.GameLabel);

    List<string> keywords = [e.Away.DisplayName, e.Home.DisplayName];
    if (!string.IsNullOrEmpty(e.VenueName)) keywords.Add(e.VenueName);
    if (!string.IsNullOrEmpty(e.VenueCity)) keywords.Add(e.VenueCity);
    if (!string.IsNullOrEmpty(e.GameLabel)) keywords.Add(e.GameLabel);

    var stopUtc = e.StartUtc.AddMinutes(length);
    var template = new ProgrammeInfo(
        "", e.StartUtc, stopUtc,
        "Premier League Soccer", matchup, description, categories, keywords,
        length, episodeNum, meta.StarRating, IsPremiere: false, IsNew: true,
        Country: "GB");

    yield return template with { ChannelId = e.Away.ChannelId };
    yield return template with { ChannelId = e.Home.ChannelId };
  }
}
