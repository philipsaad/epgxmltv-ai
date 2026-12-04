namespace EpgXmlAi.Models;

public sealed record TeamInfo(
    int Id,
    string ChannelId,
    string DisplayName,
    string LogoUrl,
    string Country = "US");

public sealed record TeamRecord(int Wins, int Losses, int Draws = 0, int Seed = 0)
{
  public bool HasGames => Wins + Losses + Draws > 0;
  public string FormatWinLoss() => $"{Wins}-{Losses}";
  public string FormatWinDrawLoss() => $"{Wins}-{Draws}-{Losses}";
}

public enum PlayoffRound
{
  RegularSeason,
  FirstRound,
  ConferenceSemifinals,
  ConferenceFinals,
  Finals
}

public sealed record GameMeta(
    bool IsPlayoff,
    PlayoffRound Round,
    int GameNumber,
    bool IsElimination,
    bool IsPremiere,
    bool IsMarquee,
    int StarRating);

public sealed record GameEntry(
    string EventId,
    DateTimeOffset StartUtc,
    TeamInfo Away,
    TeamInfo Home,
    TeamRecord AwayRecord,
    TeamRecord HomeRecord,
    string VenueName,
    string VenueCity,
    string VenueState,
    string SeriesText,
    string GameLabel,
    int SeriesGameNumber,
    int GameStatus,
    string GameStatusText)
{
  public string MatchupLabel => $"{Away.DisplayName} @ {Home.DisplayName}";
  public double HoursUntilStart => Math.Round((StartUtc - DateTimeOffset.UtcNow).TotalHours, 1);
}

public sealed record ProgrammeInfo(
    string ChannelId,
    DateTimeOffset StartUtc,
    DateTimeOffset StopUtc,
    string Title,
    string? SubTitle,
    string Desc,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> Keywords,
    int LengthMinutes,
    string? EpisodeNum,
    int StarRating,
    bool IsPremiere,
    bool IsNew,
    string Country);

public sealed record NewsArticle(
    string Id,
    string Headline,
    string Description,
    string Body,
    DateTimeOffset PublishedUtc,
    string SourceUrl,
    IReadOnlyList<int> TeamIds,
    IReadOnlyList<string> Keywords);

public sealed record NewsChunk(
    string ChunkId,
    string ArticleId,
    string Headline,
    string Text,
    DateTimeOffset PublishedUtc,
    string SourceUrl,
    IReadOnlyList<int> TeamIds,
    string ContentHash);

public sealed record RetrievedChunk(
    NewsChunk Chunk,
    float Similarity,
    float FinalScore);

public sealed record RosterPlayer(
    string Name,
    string Position,
    string Status);

public sealed record InjuryReport(
    string PlayerName,
    string TeamName,
    string Status,
    string Detail);

public sealed record GameSummaryData(
    string EventId,
    IReadOnlyList<InjuryReport> Injuries,
    IReadOnlyList<string> KeyNotes,
    string? OddsSummary,
    IReadOnlyList<string> Leaders);

public sealed record StandingsEntry(
    string TeamName,
    int Rank,
    string ConferenceOrGroup,
    string Summary);

public enum DeskTier
{
  Reuse,
  Template,
  Quick,
  Deep
}

public sealed record GameAssignment(
    GameEntry Game,
    GameMeta Meta,
    DeskTier Tier,
    string Angle,
    string Reason,
    string Fingerprint,
    string? CachedDescription = null);

public sealed record PlanSummary(
    int TotalGames,
    IReadOnlyDictionary<DeskTier, int> CountsByTier);

public sealed record DescribedGame(
    GameEntry Game,
    DeskTier Tier,
    string FinalDescription,
    string TemplateDescription,
    string Reason,
    IReadOnlyList<string> ToolsUsed,
    int EditorIterations,
    bool FellBackToTemplate,
    string ModelUsed = "none",
    bool UsedPaidKey = false);

public sealed record RunOptions(
    string League = "nba",
    int DaysAhead = 3,
    int DaysBack = 0,
    int DeepMax = 2,
    int QuickMax = 6,
    string? OutputPath = null,
    string? DescCachePath = null,
    string? EmbeddingCachePath = null,
    string? SpendLedgerPath = null,
    string? UrlOverride = null,
    bool NoAi = false,
    bool VisualizeOnly = false,
    bool IgnoreCache = false,
    bool FreeOnly = false,
    bool UsePaidForAll = false,
    bool ModelExplicitlySet = false,
    string? GeminiKey = null,
    string? PaidGeminiKey = null,
    string GeminiModel = "gemini-3.5-flash-lite",
    string? QuickModel = null,
    string? DeepModel = null,
    string? MidCompareModel = null,
    string? CompareModel = null,
    string EmbeddingModel = "gemini-embedding-001",
    int MinCallIntervalMs = 2500,
    double PrepaidBudgetUsd = 25.00)
{
  public const string DefaultFreeModel = "gemini-3.5-flash-lite";
  public const string DefaultPaidMidModel = "gemini-4-hydrogen";
  public const string DefaultPaidDeepModel = "gemini-4-neon";

  public string EffectiveQuickModel => !string.IsNullOrWhiteSpace(QuickModel) ? QuickModel : GeminiModel;
  public string EffectiveDeepModel => !string.IsNullOrWhiteSpace(DeepModel) ? DeepModel : GeminiModel;
}
