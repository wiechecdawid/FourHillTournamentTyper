using FourHillTyper.Data;
using FourHillTyper.Models;
using FourHillTyper.Services;
using Xunit;

namespace FourHillTyper.Tests;

public sealed class TyperTests
{
    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 9)]
    [InlineData(3, 8)]
    [InlineData(5, 6)]
    [InlineData(10, 1)]
    [InlineData(11, 0)]
    [InlineData(50, 0)]
    [InlineData(null, 0)]
    public void QualificationScoring_AwardsTenDownToOneForTopTen(int? actualRank, int expectedPoints)
    {
        var score = ScoringEngine.ScorePick(
            EventType.Qualification,
            predictedPosition: 1,
            competitorId: 100,
            athleteName: "KRAFT Stefan",
            nation: "AUT",
            actualRank: actualRank);

        Assert.Equal(expectedPoints, score.TotalPoints);
    }

    private static List<PredictionEntry> TopTenPicks(string eventId) =>
        Enumerable.Range(1, 10)
            .Select(pos => new PredictionEntry(1, eventId, pos, 1000 + pos, DateTimeOffset.UtcNow, $"Jumper {pos}", "POL"))
            .ToList();

    [Fact]
    public void CompetitionScoring_PerfectTopTen_Awards63Points()
    {
        var user = new UserRecord(1, "dawid", "Dawid", "hash", DateTimeOffset.UtcNow);
        var ev = TournamentSeed.GetDefaultEvents().First(e => e.Id == "oberstdorf-comp");
        var actuals = Enumerable.Range(1, 10).ToDictionary(pos => 1000 + pos, pos => pos);

        var result = ScoringEngine.ScoreUserEvent(user, ev, TopTenPicks(ev.Id), actuals);

        // Exact: 10+8+7 + 3*5 + 4*3 = 52; set bonuses: 6 + 4 + 1 = 11; total 63
        Assert.Equal(63, result.TotalPoints);
        Assert.Equal(10, result.ExactHits);
        Assert.Equal(10, result.BracketHits);
        Assert.All(result.RangeBonuses, rb => Assert.True(rb.Achieved));
    }

    [Fact]
    public void CompetitionScoring_RangeSetBonusRequiresAllJumpersInRange()
    {
        var user = new UserRecord(1, "dawid", "Dawid", "hash", DateTimeOffset.UtcNow);
        var ev = TournamentSeed.GetDefaultEvents().First(e => e.Id == "oberstdorf-comp");

        // Podium rotated (1->2, 2->3, 3->1): no exact podium points, +6 set bonus.
        // 4-6: predicted #6 finishes 7th, #7 finishes 6th -> 4-6 set broken, 7-10 set broken.
        // Exact: 4th +5, 5th +5, 8th..10th +3 each = 19. Bonus: 6. Total 25.
        var actuals = new Dictionary<int, int>
        {
            [1001] = 2, [1002] = 3, [1003] = 1,
            [1004] = 4, [1005] = 5, [1006] = 7,
            [1007] = 6, [1008] = 8, [1009] = 9, [1010] = 10,
        };

        var result = ScoringEngine.ScoreUserEvent(user, ev, TopTenPicks(ev.Id), actuals);

        Assert.Equal(25, result.TotalPoints);
        Assert.True(result.RangeBonuses[0].Achieved);
        Assert.Equal(6, result.RangeBonuses[0].Points);
        Assert.False(result.RangeBonuses[1].Achieved);
        Assert.Equal(2, result.RangeBonuses[1].InRangeCount);
        Assert.False(result.RangeBonuses[2].Achieved);
        Assert.Equal(5, result.ExactHits);
    }

    [Fact]
    public void CompetitionScoring_SinglePickScoresOnlyExactPosition()
    {
        var podiumSwap = ScoringEngine.ScorePick(EventType.Competition, 1, 101, "A", "AUT", actualRank: 3);
        Assert.Equal(0, podiumSwap.TotalPoints);
        Assert.True(podiumSwap.InRange);

        var cross = ScoringEngine.ScorePick(EventType.Competition, 2, 102, "B", "AUT", actualRank: 4);
        Assert.Equal(0, cross.TotalPoints);
        Assert.False(cross.InRange);

        Assert.Equal(10, ScoringEngine.ScorePick(EventType.Competition, 1, 1, "x", "x", 1).TotalPoints);
        Assert.Equal(8, ScoringEngine.ScorePick(EventType.Competition, 2, 1, "x", "x", 2).TotalPoints);
        Assert.Equal(7, ScoringEngine.ScorePick(EventType.Competition, 3, 1, "x", "x", 3).TotalPoints);
        Assert.Equal(5, ScoringEngine.ScorePick(EventType.Competition, 5, 1, "x", "x", 5).TotalPoints);
        Assert.Equal(3, ScoringEngine.ScorePick(EventType.Competition, 9, 1, "x", "x", 9).TotalPoints);
    }

    [Fact]
    public void CompetitionScoring_HandlesOfficialFisTiesStrictlyByFisRank()
    {
        // Two jumpers tie for 3rd place in official FIS results (both have rank = 3)
        var user = new UserRecord(1, "anna", "Anna", "hash", DateTimeOffset.UtcNow);
        var ev = TournamentSeed.GetDefaultEvents().First(e => e.Id == "gapa-comp");

        var picks = new List<PredictionEntry>
        {
            new(1, ev.Id, 1, 200, DateTimeOffset.UtcNow, "Winner", "POL"),
            new(1, ev.Id, 2, 201, DateTimeOffset.UtcNow, "Tied Jumper A", "AUT"),
            new(1, ev.Id, 3, 202, DateTimeOffset.UtcNow, "Tied Jumper B", "SLO"),
        };

        var actualRanks = new Dictionary<int, int>
        {
            [200] = 1, // exact 1st => 10
            [201] = 3, // tied 3rd, predicted #2 => 0 exact, but in podium
            [202] = 3, // tied 3rd, predicted #3 => exact 7
        };

        // 10 + 7 + podium set bonus 6 = 23
        var score = ScoringEngine.ScoreUserEvent(user, ev, picks, actualRanks);
        Assert.Equal(23, score.TotalPoints);
        Assert.Equal(2, score.ExactHits);
    }

    [Fact]
    public void OverallTournamentScoring_MultipliesSingleCompetitionByTen()
    {
        Assert.Equal(100, ScoringEngine.ScorePick(EventType.Overall, 1, 301, "PREVC Domen", "SLO", actualRank: 1).TotalPoints);
        Assert.Equal(80, ScoringEngine.ScorePick(EventType.Overall, 2, 302, "HOERL Jan", "AUT", actualRank: 2).TotalPoints);
        Assert.Equal(70, ScoringEngine.ScorePick(EventType.Overall, 3, 303, "EMBACHER Stephan", "AUT", actualRank: 3).TotalPoints);
        Assert.Equal(0, ScoringEngine.ScorePick(EventType.Overall, 7, 307, "STOCH Kamil", "POL", actualRank: 10).TotalPoints);

        var user = new UserRecord(1, "dawid", "Dawid", "hash", DateTimeOffset.UtcNow);
        var ev = TournamentSeed.GetDefaultEvents().First(e => e.EventType == EventType.Overall);
        var actuals = Enumerable.Range(1, 10).ToDictionary(pos => 1000 + pos, pos => pos);
        Assert.Equal(630, ScoringEngine.ScoreUserEvent(user, ev, TopTenPicks(ev.Id), actuals).TotalPoints);
    }

    [Fact]
    public void FisHtmlParser_ParsesRealCupStandingsAndRaceResults()
    {
        const string sampleCupHtml = """
            <div class="table__body">
                <div class="tbody">
                    <a class="table-row  reset-padding" href="https://www.fis-ski.com/DB/general/athlete-biography.html?sectorcode=JP&competitorid=229566&type=cups&cupcode=WC" target="_self">
                        <div class="container g-row">
                            <div class="g-xs-10 g-sm-9 g-md-4 g-lg-4 justify-left bold align-xs-top">
                                EMBACHER Stephan
                            </div>
                            <div class="g-xs-5 g-sm-3 g-md-2 g-lg-2 justify-left">
                                <div class="country country_flag">
                                    <span class="country__name-short">AUT</span>
                                </div>
                            </div>
                            <div class="g-xs-9 g-sm-12 g-md-16 g-lg-16">
                                <div class="g-xs-5 g-sm-4 g-md-5 g-lg-8 justify-right bold">1</div>
                                <div class="pl-xs-1 pl-sm-1 g-xs-10 g-sm-7 g-md-9 g-lg-8 justify-right bold">666</div>
                            </div>
                        </div>
                    </a>
                </div>
            </div>
            """;

        var athletes = FisHtmlParser.ParseCupStandings(sampleCupHtml, includeWcStats: true);
        Assert.Single(athletes);
        Assert.Equal(229566, athletes[0].CompetitorId);
        Assert.Equal("EMBACHER Stephan", athletes[0].FullName);
        Assert.Equal("AUT", athletes[0].Nation);
        Assert.Equal(1, athletes[0].WorldCupRank);
        Assert.Equal(666, athletes[0].WorldCupPoints);

        var rowsHtml = string.Join("\n", Enumerable.Range(1, 10).Select(i => $"""
            <a class="table-row" href="https://www.fis-ski.com/DB/general/athlete-biography.html?sectorcode=jp&amp;competitorid={180000 + i}&amp;type=result">
                <div class="g-row container">
                    <div class="g-row justify-sb">
                        <div class="g-lg-1 g-md-1 g-sm-1 g-xs-2 justify-right pr-1 bold">{i}</div>
                        <div class="g-lg-2 g-md-2 g-sm-2 hidden-xs justify-right gray pr-1">{7000 + i}</div>
                        <div class="g-lg g-md g-sm g-xs justify-left bold">ATHLETE {i}</div>
                        <div class="g-lg-2 g-md-2 g-sm-2 g-xs-3 justify-left">
                            <span class="country__name-short">POL</span>
                        </div>
                        <div class="g-lg-2 g-md-2 g-sm-3 g-xs-5 justify-right blue bold hidden-sm hidden-xs">{310.5 - i}</div>
                    </div>
                </div>
            </a>
            """));

        var racePageHtml = $"""
            <div class="thead">Rank Athlete Tot. Points</div>
            <div id="events-info-results" class="table__body"><div class="tbody">{rowsHtml}</div></div>
            """;

        var parsedRace = FisHtmlParser.ParseRaceResults(racePageHtml);
        Assert.True(parsedRace.HasOfficialResults);
        Assert.Equal(10, parsedRace.RankedResults.Count);
        Assert.Equal(180001, parsedRace.RankedResults[0].Athlete.CompetitorId);
        Assert.Equal(1, parsedRace.RankedResults[0].Rank);
    }

    [Fact]
    public void SqliteRepository_RoundTripsUsersPredictionsResultsAndLeaderboard()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"typer_test_{Guid.NewGuid():N}.db");
        try
        {
            var repo = new SqliteRepository(tempDb);
            repo.Initialize();

            var events = repo.GetAllEvents();
            Assert.Equal(9, events.Count);

            var overall = events.Single(e => e.Id == "overall");
            var firstQuali = events.Single(e => e.Id == "oberstdorf-quali");
            Assert.Equal(firstQuali.StartsAtUtc, overall.StartsAtUtc);

            var hash = PasswordHasher.HashPassword("secret123");
            Assert.True(PasswordHasher.VerifyPassword("secret123", hash));
            Assert.False(PasswordHasher.VerifyPassword("wrong", hash));

            var user = repo.CreateUser("skijumper", "Ski Jumper", hash);
            Assert.NotNull(user);

            var athletes = repo.GetAllAthletes();
            Assert.True(athletes.Count >= 20);

            var top10Ids = athletes.Take(10).Select(a => a.CompetitorId).ToList();
            repo.SaveUserPredictions(user!.Id, "oberstdorf-comp", top10Ids, DateTimeOffset.UtcNow);
            repo.SaveUserPredictions(user.Id, "oberstdorf-quali", [top10Ids[0]], DateTimeOffset.UtcNow);

            var savedCompPicks = repo.GetUserPredictions(user.Id, "oberstdorf-comp");
            Assert.Equal(10, savedCompPicks.Count);

            // Save official results for oberstdorf-quali where user's pick finished 2nd => 9 pts
            var qualiResults = athletes.Take(10)
                .Select((a, idx) => (
                    Athlete: a,
                    Rank: idx == 0 ? 2 : (idx == 1 ? 1 : idx + 1),
                    PointsText: "145.0"))
                .ToList();
            repo.SaveEventResults("oberstdorf-quali", qualiResults, EventStatus.Official, DateTimeOffset.UtcNow);

            var lb = ScoringEngine.BuildLeaderboard(
                repo.GetAllUsers(),
                repo.GetAllEvents(),
                repo.GetAllResultsByEvent(),
                repo.GetAllPredictions());

            Assert.Single(lb);
            Assert.Equal(9, lb[0].OfficialPoints);
            Assert.Equal(9, lb[0].QualiPoints);
        }
        finally
        {
            if (File.Exists(tempDb)) File.Delete(tempDb);
            if (File.Exists(tempDb + "-wal")) File.Delete(tempDb + "-wal");
            if (File.Exists(tempDb + "-shm")) File.Delete(tempDb + "-shm");
        }
    }
}
