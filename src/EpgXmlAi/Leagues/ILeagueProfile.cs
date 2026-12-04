using EpgXmlAi.Models;

namespace EpgXmlAi.Leagues;

public interface ILeagueProfile
{
  string Key { get; }
  string DisplayName { get; }
  string SportName { get; }
  string GeneratorName { get; }
  string LeagueLogoUrl { get; }
  string DefaultOutputPath { get; }
  string DefaultDescCachePath { get; }
  string DefaultReportPath { get; }
  string ScoreboardUrl { get; }
  string LeagueNewsUrl { get; }
  string StandingsUrl { get; }
  string SummaryUrlTemplate { get; }
  string TeamNewsUrlTemplate { get; }
  string TeamRosterUrlTemplate { get; }
  IReadOnlyDictionary<int, TeamInfo> AllTeams { get; }

  GameMeta DeriveGameMeta(GameEntry game);
  string BuildTemplateDescription(GameEntry game, GameMeta meta);
  string BuildFactSheet(GameEntry game, GameMeta meta);
  IEnumerable<ProgrammeInfo> DeriveProgrammePair(GameEntry game, GameMeta meta, string description);
}
