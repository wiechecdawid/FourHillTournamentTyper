using FourHillTyper.Models;

namespace FourHillTyper.Services;

public static class ScoringEngine
{
    /// <summary>Range definitions: label, from, to, set bonus (all jumpers in range guessed, any order).</summary>
    public static readonly (string Label, int From, int To, int Bonus)[] Ranges =
    [
        ("Podium 1–3", 1, 3, 6),
        ("Places 4–6", 4, 6, 4),
        ("Places 7–10", 7, 10, 1),
    ];

    public static PickScoreDetail ScorePick(
        EventType eventType,
        int predictedPosition,
        int competitorId,
        string athleteName,
        string nation,
        int? actualRank)
    {
        if (eventType == EventType.Qualification)
        {
            if (predictedPosition != 1 || actualRank is null || actualRank < 1 || actualRank > 10)
            {
                return new PickScoreDetail(predictedPosition, competitorId, athleteName, nation, actualRank,
                    BasePoints: 0, ExactPositionBonus: 0, Multiplier: 1, TotalPoints: 0, InRange: false);
            }

            // 10 pts for 1st, 9 for 2nd, 8 for 3rd ... 1 for 10th
            var pts = 11 - actualRank.Value;
            return new PickScoreDetail(predictedPosition, competitorId, athleteName, nation, actualRank,
                BasePoints: pts, ExactPositionBonus: 0, Multiplier: 1, TotalPoints: pts, InRange: true);
        }

        var multiplier = eventType == EventType.Overall ? 10 : 1;
        var inRange = IsInSameRange(predictedPosition, actualRank);
        var exactBonus = actualRank == predictedPosition ? ExactPoints(predictedPosition) : 0;

        return new PickScoreDetail(predictedPosition, competitorId, athleteName, nation, actualRank,
            BasePoints: 0, ExactPositionBonus: exactBonus, Multiplier: multiplier,
            TotalPoints: exactBonus * multiplier, InRange: inRange);
    }

    /// <summary>Exact-position points: 1st 10, 2nd 8, 3rd 7, 4–6 5 each, 7–10 3 each.</summary>
    public static int ExactPoints(int position) => position switch
    {
        1 => 10,
        2 => 8,
        3 => 7,
        >= 4 and <= 6 => 5,
        >= 7 and <= 10 => 3,
        _ => 0
    };

    private static bool IsInSameRange(int predictedPos, int? actualRank)
    {
        if (actualRank is null)
        {
            return false;
        }

        foreach (var r in Ranges)
        {
            if (predictedPos >= r.From && predictedPos <= r.To)
            {
                return actualRank >= r.From && actualRank <= r.To;
            }
        }

        return false;
    }

    public static EventUserScore ScoreUserEvent(
        UserRecord user,
        TournamentEvent ev,
        IReadOnlyList<PredictionEntry> userPicks,
        IReadOnlyDictionary<int, int> actualRanksByCompetitor)
    {
        var details = new List<PickScoreDetail>(userPicks.Count);
        var totalPoints = 0;
        var exactHits = 0;
        var bracketHits = 0;

        foreach (var pick in userPicks.OrderBy(p => p.Position))
        {
            int? actualRank = actualRanksByCompetitor.TryGetValue(pick.CompetitorId, out var r) ? r : null;
            var detail = ScorePick(ev.EventType, pick.Position, pick.CompetitorId, pick.AthleteName, pick.Nation, actualRank);

            details.Add(detail);
            totalPoints += detail.TotalPoints;

            if (ev.EventType == EventType.Qualification)
            {
                if (actualRank == 1)
                {
                    exactHits++;
                }
            }
            else if (detail.ExactPositionBonus > 0)
            {
                exactHits++;
            }

            if (detail.InRange)
            {
                bracketHits++;
            }
        }

        var rangeBonuses = new List<RangeBonusDetail>();
        if (ev.EventType != EventType.Qualification)
        {
            var multiplier = ev.EventType == EventType.Overall ? 10 : 1;
            foreach (var range in Ranges)
            {
                var slotCount = range.To - range.From + 1;
                var rangeDetails = details
                    .Where(d => d.PredictedPosition >= range.From && d.PredictedPosition <= range.To)
                    .ToList();
                var achieved = rangeDetails.Count == slotCount && rangeDetails.All(d => d.InRange);
                var pts = achieved ? range.Bonus * multiplier : 0;
                totalPoints += pts;
                rangeBonuses.Add(new RangeBonusDetail(range.Label, range.From, range.To, achieved, pts,
                    rangeDetails.Count(d => d.InRange), slotCount));
            }
        }

        return new EventUserScore(
            UserId: user.Id,
            Username: user.Username,
            DisplayName: user.DisplayName,
            EventId: ev.Id,
            TotalPoints: totalPoints,
            ExactHits: exactHits,
            BracketHits: bracketHits,
            Details: details,
            RangeBonuses: rangeBonuses);
    }

    public static IReadOnlyList<LeaderboardEntry> BuildLeaderboard(
        IReadOnlyList<UserRecord> users,
        IReadOnlyList<TournamentEvent> events,
        IReadOnlyDictionary<string, List<EventResultRow>> resultsByEvent,
        IReadOnlyList<PredictionEntry> allPredictions)
    {
        var activeEventIds = events
            .Where(e => e.Status != EventStatus.Cancelled)
            .Select(e => e.Id)
            .ToHashSet(StringComparer.Ordinal);

        var picksByUserAndEvent = new Dictionary<(long UserId, string EventId), List<PredictionEntry>>();
        var submittedEventsByUser = new Dictionary<long, HashSet<string>>();

        foreach (var p in allPredictions)
        {
            var key = (p.UserId, p.EventId);
            if (!picksByUserAndEvent.TryGetValue(key, out var list))
            {
                list = [];
                picksByUserAndEvent[key] = list;
            }

            list.Add(p);

            if (!activeEventIds.Contains(p.EventId))
            {
                continue;
            }

            if (!submittedEventsByUser.TryGetValue(p.UserId, out var set))
            {
                set = new HashSet<string>(StringComparer.Ordinal);
                submittedEventsByUser[p.UserId] = set;
            }

            set.Add(p.EventId);
        }

        var rankMaps = new Dictionary<string, Dictionary<int, int>>(StringComparer.Ordinal);
        foreach (var (eventId, rows) in resultsByEvent)
        {
            var map = new Dictionary<int, int>(rows.Count);
            foreach (var row in rows)
            {
                map[row.CompetitorId] = row.Rank;
            }

            rankMaps[eventId] = map;
        }

        var rawEntries = new List<(
            UserRecord User,
            int OfficialPoints,
            int QualiPoints,
            int CompPoints,
            int OverallPoints,
            int ProvisionalOverallPoints,
            int ExactHits,
            int SubmittedCount)>(users.Count);

        foreach (var user in users)
        {
            var qualiPts = 0;
            var compPts = 0;
            var overallPts = 0;
            var provisionalOverallPts = 0;
            var exactHits = 0;

            foreach (var ev in events)
            {
                if (ev.Status != EventStatus.Official && ev.Status != EventStatus.Provisional)
                {
                    continue;
                }

                if (!rankMaps.TryGetValue(ev.Id, out var rankMap) || rankMap.Count == 0)
                {
                    continue;
                }

                if (!picksByUserAndEvent.TryGetValue((user.Id, ev.Id), out var userPicks) || userPicks.Count == 0)
                {
                    continue;
                }

                var score = ScoreUserEvent(user, ev, userPicks, rankMap);
                if (ev.Status == EventStatus.Provisional && ev.EventType == EventType.Overall)
                {
                    provisionalOverallPts += score.TotalPoints;
                    continue;
                }

                if (ev.Status == EventStatus.Official)
                {
                    exactHits += score.ExactHits;
                    switch (ev.EventType)
                    {
                        case EventType.Qualification:
                            qualiPts += score.TotalPoints;
                            break;
                        case EventType.Competition:
                            compPts += score.TotalPoints;
                            break;
                        case EventType.Overall:
                            overallPts += score.TotalPoints;
                            break;
                    }
                }
            }

            var submittedCount = submittedEventsByUser.TryGetValue(user.Id, out var s) ? s.Count : 0;
            var officialTotal = qualiPts + compPts + overallPts;
            rawEntries.Add((user, officialTotal, qualiPts, compPts, overallPts, provisionalOverallPts, exactHits, submittedCount));
        }

        var sorted = rawEntries
            .OrderByDescending(e => e.OfficialPoints)
            .ThenByDescending(e => e.ExactHits)
            .ThenByDescending(e => e.SubmittedCount)
            .ThenBy(e => e.User.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var leaderboard = new List<LeaderboardEntry>(sorted.Count);
        var currentRank = 1;
        for (var i = 0; i < sorted.Count; i++)
        {
            if (i > 0 &&
                (sorted[i].OfficialPoints != sorted[i - 1].OfficialPoints ||
                 sorted[i].ExactHits != sorted[i - 1].ExactHits))
            {
                currentRank = i + 1;
            }

            var item = sorted[i];
            leaderboard.Add(new LeaderboardEntry(
                Rank: currentRank,
                UserId: item.User.Id,
                Username: item.User.Username,
                DisplayName: item.User.DisplayName,
                OfficialPoints: item.OfficialPoints,
                QualiPoints: item.QualiPoints,
                CompetitionPoints: item.CompPoints,
                OverallPoints: item.OverallPoints,
                ProvisionalOverallPoints: item.ProvisionalOverallPoints,
                ExactHits: item.ExactHits,
                SubmittedEventsCount: item.SubmittedCount));
        }

        return leaderboard;
    }
}
