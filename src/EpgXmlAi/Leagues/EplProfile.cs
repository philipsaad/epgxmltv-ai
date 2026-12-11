using EpgXmlAi.Models;

namespace EpgXmlAi.Leagues;

public sealed class EplProfile : SoccerLeagueProfileBase
{
  private static readonly HashSet<int> BigSixIds = [359, 363, 364, 382, 360, 367];

  protected override string EspnLeagueSlug => "eng.1";
  protected override string CountryCode => "GB";
  protected override string CompetitionName => "English Premier League";
  protected override string MarqueeClashLabel => "Big Six clash";
  protected override IReadOnlySet<int> MarqueeTeamIds => BigSixIds;

  public override string Key => "epl";
  public override string DisplayName => "Premier League";
  public override string LeagueLogoUrl => "https://a.espncdn.com/i/leaguelogos/soccer/500-dark/23.png";

  public override IReadOnlyDictionary<int, TeamInfo> AllTeams { get; } = new Dictionary<int, TeamInfo>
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
}
