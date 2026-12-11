using System.Text;
using EpgXmlAi.Models;

namespace EpgXmlAi.Leagues;

public abstract class SoccerLeagueProfileBase : ILeagueProfile
{
  protected abstract string EspnLeagueSlug { get; }
  protected abstract string CountryCode { get; }
  protected abstract string CompetitionName { get; }
  protected abstract string MarqueeClashLabel { get; }
  protected abstract IReadOnlySet<int> MarqueeTeamIds { get; }

  public abstract string Key { get; }
  public abstract string DisplayName { get; }
  public abstract string LeagueLogoUrl { get; }
  public abstract IReadOnlyDictionary<int, TeamInfo> AllTeams { get; }

  public string SportName => "Soccer";
  public string GeneratorName => $"epgxmltv-ai-{Key}/1.0";
  public string DefaultOutputPath => $"output/{Key}-agentic.xml";
  public string DefaultDescCachePath => $"cache/{Key}-agentic-descriptions.json";
  public string DefaultReportPath => $"output/{Key}-agentic-report.md";
  public string ScoreboardUrl => $"https://site.web.api.espn.com/apis/site/v2/sports/soccer/{EspnLeagueSlug}/scoreboard";
  public string LeagueNewsUrl => $"https://site.api.espn.com/apis/site/v2/sports/soccer/{EspnLeagueSlug}/news?limit=50";
  public string StandingsUrl => $"https://site.web.api.espn.com/apis/v2/sports/soccer/{EspnLeagueSlug}/standings";
  public string SummaryUrlTemplate => $"https://site.web.api.espn.com/apis/site/v2/sports/soccer/{EspnLeagueSlug}/summary?event={{0}}";
  public string TeamNewsUrlTemplate => $"https://site.api.espn.com/apis/site/v2/sports/soccer/{EspnLeagueSlug}/news?team={{0}}&limit=10";
  public string TeamRosterUrlTemplate => $"https://site.api.espn.com/apis/site/v2/sports/soccer/{EspnLeagueSlug}/teams/{{0}}/roster";

  public GameMeta DeriveGameMeta(GameEntry e)
  {
    bool awayBig = MarqueeTeamIds.Contains(e.Away.Id);
    bool homeBig = MarqueeTeamIds.Contains(e.Home.Id);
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
    sb.Append(!string.IsNullOrEmpty(e.GameLabel) ? $"{e.GameLabel}. " : $"{DisplayName}. ");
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
    sb.AppendLine($"Competition: {CompetitionName}");
    if (!string.IsNullOrEmpty(e.GameLabel)) sb.AppendLine($"Matchweek: {e.GameLabel}");
    if (meta.StarRating == 5) sb.AppendLine($"Prestige: {MarqueeClashLabel}");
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

    List<string> categories = ["Live", "New", "Sports", "Sports event", "Soccer", "Football", DisplayName, "HD"];
    if (!string.IsNullOrEmpty(e.GameLabel)) categories.Add(e.GameLabel);

    List<string> keywords = [e.Away.DisplayName, e.Home.DisplayName];
    if (!string.IsNullOrEmpty(e.VenueName)) keywords.Add(e.VenueName);
    if (!string.IsNullOrEmpty(e.VenueCity)) keywords.Add(e.VenueCity);
    if (!string.IsNullOrEmpty(e.GameLabel)) keywords.Add(e.GameLabel);

    var stopUtc = e.StartUtc.AddMinutes(length);
    var template = new ProgrammeInfo(
        "", e.StartUtc, stopUtc,
        $"{DisplayName} Soccer", matchup, description, categories, keywords,
        length, episodeNum, meta.StarRating, IsPremiere: false, IsNew: true,
        Country: CountryCode);

    yield return template with { ChannelId = e.Away.ChannelId };
    yield return template with { ChannelId = e.Home.ChannelId };
  }
}
