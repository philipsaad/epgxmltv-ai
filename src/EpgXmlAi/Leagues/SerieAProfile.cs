using EpgXmlAi.Models;

namespace EpgXmlAi.Leagues;

public sealed class SerieAProfile : SoccerLeagueProfileBase
{
  // Internazionale, AC Milan, Juventus, Napoli, AS Roma, Lazio, Atalanta
  private static readonly HashSet<int> MarqueeIds = [110, 103, 111, 114, 104, 112, 105];

  protected override string EspnLeagueSlug => "ita.1";
  protected override string CountryCode => "IT";
  protected override string CompetitionName => "Italian Serie A";
  protected override string MarqueeClashLabel => "Marquee Serie A clash";
  protected override IReadOnlySet<int> MarqueeTeamIds => MarqueeIds;

  public override string Key => "seriea";
  public override string DisplayName => "Serie A";
  public override string LeagueLogoUrl => "https://a.espncdn.com/i/leaguelogos/soccer/500-dark/12.png";

  public override IReadOnlyDictionary<int, TeamInfo> AllTeams { get; } = new Dictionary<int, TeamInfo>
  {
    [103] = new(103, "SerieA-ACMilan.it", "AC Milan", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/103.png", "IT"),
    [104] = new(104, "SerieA-ASRoma.it", "AS Roma", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/104.png", "IT"),
    [105] = new(105, "SerieA-Atalanta.it", "Atalanta", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/105.png", "IT"),
    [107] = new(107, "SerieA-Bologna.it", "Bologna", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/107.png", "IT"),
    [2925] = new(2925, "SerieA-Cagliari.it", "Cagliari", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/2925.png", "IT"),
    [2572] = new(2572, "SerieA-Como.it", "Como", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/2572.png", "IT"),
    [109] = new(109, "SerieA-Fiorentina.it", "Fiorentina", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/109.png", "IT"),
    [4057] = new(4057, "SerieA-Frosinone.it", "Frosinone", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/4057.png", "IT"),
    [3263] = new(3263, "SerieA-Genoa.it", "Genoa", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/3263.png", "IT"),
    [110] = new(110, "SerieA-Internazionale.it", "Internazionale", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/110.png", "IT"),
    [111] = new(111, "SerieA-Juventus.it", "Juventus", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/111.png", "IT"),
    [112] = new(112, "SerieA-Lazio.it", "Lazio", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/112.png", "IT"),
    [113] = new(113, "SerieA-Lecce.it", "Lecce", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/113.png", "IT"),
    [4007] = new(4007, "SerieA-Monza.it", "Monza", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/4007.png", "IT"),
    [114] = new(114, "SerieA-Napoli.it", "Napoli", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/114.png", "IT"),
    [115] = new(115, "SerieA-Parma.it", "Parma", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/115.png", "IT"),
    [3997] = new(3997, "SerieA-Sassuolo.it", "Sassuolo", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/3997.png", "IT"),
    [239] = new(239, "SerieA-Torino.it", "Torino", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/239.png", "IT"),
    [118] = new(118, "SerieA-Udinese.it", "Udinese", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/118.png", "IT"),
    [17530] = new(17530, "SerieA-Venezia.it", "Venezia", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/17530.png", "IT"),
  };
}
