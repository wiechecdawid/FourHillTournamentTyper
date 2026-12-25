namespace FourHillTyper.Models;

public enum EventType
{
    Overall = 0,
    Qualification = 1,
    Competition = 2
}

public enum EventStatus
{
    Upcoming = 0,
    Provisional = 1,
    Official = 2,
    Cancelled = 3
}

public sealed record UserRecord(
    long Id,
    string Username,
    string DisplayName,
    string PasswordHash,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc = null)
{
    public DateTimeOffset EffectiveUpdatedAtUtc => UpdatedAtUtc ?? CreatedAtUtc;
}

public sealed record AthleteRecord(
    int CompetitorId,
    string FisCode,
    string FullName,
    string Nation,
    int? WorldCupRank,
    int WorldCupPoints,
    bool InCoreRoster = true);

public sealed record TournamentEvent(
    string Id,
    int FisEventId,
    int FisRaceId,
    string FisCodex,
    EventType EventType,
    int HillOrder,
    int SortOrder,
    string Venue,
    string Country,
    string HillName,
    string Title,
    DateTimeOffset StartsAtUtc,
    EventStatus Status,
    DateTimeOffset? LastSyncedAtUtc)
{
    public int MaxPicks => EventType == EventType.Qualification ? 1 : 10;

    public bool IsLocked(DateTimeOffset nowUtc) =>
        Status == EventStatus.Official ||
        Status == EventStatus.Cancelled ||
        nowUtc >= StartsAtUtc;

    public string FisResultsUrl =>
        $"https://www.fis-ski.com/DB/general/results.html?sectorcode=JP&raceid={FisRaceId}";

    public string FisEventUrl =>
        $"https://www.fis-ski.com/DB/general/event-details.html?sectorcode=JP&eventid={FisEventId}&seasoncode=2027";
}

public sealed record EventResultRow(
    string EventId,
    int CompetitorId,
    int Rank,
    string PointsText,
    string AthleteName = "",
    string Nation = "");

public sealed record PredictionEntry(
    long UserId,
    string EventId,
    int Position,
    int CompetitorId,
    DateTimeOffset UpdatedAtUtc,
    string AthleteName = "",
    string Nation = "");

public sealed record PickScoreDetail(
    int PredictedPosition,
    int CompetitorId,
    string AthleteName,
    string Nation,
    int? ActualRank,
    int BasePoints,
    int ExactPositionBonus,
    int Multiplier,
    int TotalPoints,
    bool InRange);

/// <summary>Set bonus for guessing all jumpers of a range (any order).</summary>
public sealed record RangeBonusDetail(
    string Label,
    int FromPos,
    int ToPos,
    bool Achieved,
    int Points,
    int InRangeCount,
    int SlotCount);

public sealed record EventUserScore(
    long UserId,
    string Username,
    string DisplayName,
    string EventId,
    int TotalPoints,
    int ExactHits,
    int BracketHits,
    IReadOnlyList<PickScoreDetail> Details,
    IReadOnlyList<RangeBonusDetail> RangeBonuses);

public sealed record LeaderboardEntry(
    int Rank,
    long UserId,
    string Username,
    string DisplayName,
    int OfficialPoints,
    int QualiPoints,
    int CompetitionPoints,
    int OverallPoints,
    int ProvisionalOverallPoints,
    int ExactHits,
    int SubmittedEventsCount);

public sealed record SyncStatusRecord(
    DateTimeOffset SyncedAtUtc,
    string Status,
    string Message);
