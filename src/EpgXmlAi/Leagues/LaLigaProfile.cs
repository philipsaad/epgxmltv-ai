using EpgXmlAi.Models;

namespace EpgXmlAi.Leagues;

public sealed class LaLigaProfile : SoccerLeagueProfileBase
{
  // Barcelona, Real Madrid, Atlético Madrid, Villarreal, Athletic Club, Real Sociedad, Real Betis, Sevilla
  private static readonly HashSet<int> MarqueeIds = [83, 86, 1068, 102, 93, 89, 244, 243];

  protected override string EspnLeagueSlug => "esp.1";
  protected override string CountryCode => "ES";
  protected override string CompetitionName => "Spanish La Liga";
  protected override string MarqueeClashLabel => "Marquee La Liga clash";
  protected override IReadOnlySet<int> MarqueeTeamIds => MarqueeIds;

  public override string Key => "laliga";
  public override string DisplayName => "La Liga";
  public override string LeagueLogoUrl => "https://a.espncdn.com/i/leaguelogos/soccer/500-dark/15.png";

  public override IReadOnlyDictionary<int, TeamInfo> AllTeams { get; } = new Dictionary<int, TeamInfo>
  {
    [96] = new(96, "LaLiga-Alaves.es", "Alavés", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/96.png", "ES"),
    [93] = new(93, "LaLiga-AthleticClub.es", "Athletic Club", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/93.png", "ES"),
    [1068] = new(1068, "LaLiga-AtleticoMadrid.es", "Atlético Madrid", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/1068.png", "ES"),
    [83] = new(83, "LaLiga-Barcelona.es", "Barcelona", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/83.png", "ES"),
    [85] = new(85, "LaLiga-CeltaVigo.es", "Celta Vigo", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/85.png", "ES"),
    [90] = new(90, "LaLiga-Deportivo.es", "Deportivo", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/90.png", "ES"),
    [3751] = new(3751, "LaLiga-Elche.es", "Elche", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/3751.png", "ES"),
    [88] = new(88, "LaLiga-Espanyol.es", "Espanyol", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/88.png", "ES"),
    [2922] = new(2922, "LaLiga-Getafe.es", "Getafe", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/2922.png", "ES"),
    [1538] = new(1538, "LaLiga-Levante.es", "Levante", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/1538.png", "ES"),
    [99] = new(99, "LaLiga-Malaga.es", "Málaga", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/99.png", "ES"),
    [97] = new(97, "LaLiga-Osasuna.es", "Osasuna", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/97.png", "ES"),
    [87] = new(87, "LaLiga-RacingSantander.es", "Racing Santander", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/87.png", "ES"),
    [101] = new(101, "LaLiga-RayoVallecano.es", "Rayo Vallecano", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/101.png", "ES"),
    [244] = new(244, "LaLiga-RealBetis.es", "Real Betis", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/244.png", "ES"),
    [86] = new(86, "LaLiga-RealMadrid.es", "Real Madrid", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/86.png", "ES"),
    [89] = new(89, "LaLiga-RealSociedad.es", "Real Sociedad", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/89.png", "ES"),
    [243] = new(243, "LaLiga-Sevilla.es", "Sevilla", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/243.png", "ES"),
    [94] = new(94, "LaLiga-Valencia.es", "Valencia", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/94.png", "ES"),
    [102] = new(102, "LaLiga-Villarreal.es", "Villarreal", "https://a.espncdn.com/i/teamlogos/soccer/500-dark/102.png", "ES"),
  };
}
