using System.Security.Cryptography;
using System.Text;
using FourHillTyper.Data;
using FourHillTyper.Models;
using FourHillTyper.Services;
using FourHillTyper.Views;
using Microsoft.Extensions.Logging.Abstractions;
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

    [Fact]
    public void FisHtmlParser_ParsesActiveBiographiesStrictlyMaleAndActive()
    {
        const string html = """
            <a class="table-row" href="https://www.fis-ski.com/DB/general/athlete-biography.html?sectorcode=JP&amp;competitorid=220865">
              <div class="container g-row pl-xs-0_4">
                <div class="g-lg-3 g-md-4 g-sm-4 g-xs-5 justify-left flex-sm-wrap flex-xs-wrap">
                  <div class="g-lg g-md g-sm-24 g-xs-24 justify-left"><div class="clip-xs">Active</div></div>
                  <div class="g-lg g-md g-sm-24 g-xs-24 justify-left">8056</div>
                </div>
                <div class="g-lg g-md g-sm g-xs justify-left flex-sm-wrap flex-xs-wrap">AMILKIEWICZ Tymoteusz</div>
                <div class="g-lg-1 g-md-2 g-sm-3 g-xs-3 justify-left">
                  <span class="country__name-short">POL</span>
                </div>
                <div class="gender"><div class="gender__inner"><div class="gender__item gender__item_m bold">M</div></div></div>
              </div>
            </a>
            <a class="table-row" href="https://www.fis-ski.com/DB/general/athlete-biography.html?sectorcode=JP&amp;competitorid=111111">
              <div class="container g-row pl-xs-0_4">
                <div class="g-lg-3 g-md-4 g-sm-4 g-xs-5 justify-left flex-sm-wrap flex-xs-wrap">
                  <div class="g-lg g-md g-sm-24 g-xs-24 justify-left"><div class="clip-xs">Not Active</div></div>
                  <div class="g-lg g-md g-sm-24 g-xs-24 justify-left">1234</div>
                </div>
                <div class="g-lg g-md g-sm g-xs justify-left flex-sm-wrap flex-xs-wrap">RETIRED Jumper</div>
                <div class="g-lg-1 g-md-2 g-sm-3 g-xs-3 justify-left">
                  <span class="country__name-short">POL</span>
                </div>
                <div class="gender"><div class="gender__inner"><div class="gender__item gender__item_m bold">M</div></div></div>
              </div>
            </a>
            <a class="table-row" href="https://www.fis-ski.com/DB/general/athlete-biography.html?sectorcode=JP&amp;competitorid=222222">
              <div class="container g-row pl-xs-0_4">
                <div class="g-lg-3 g-md-4 g-sm-4 g-xs-5 justify-left flex-sm-wrap flex-xs-wrap">
                  <div class="g-lg g-md g-sm-24 g-xs-24 justify-left"><div class="clip-xs">Active</div></div>
                  <div class="g-lg g-md g-sm-24 g-xs-24 justify-left">5678</div>
                </div>
                <div class="g-lg g-md g-sm g-xs justify-left flex-sm-wrap flex-xs-wrap">FEMALE Jumper</div>
                <div class="g-lg-1 g-md-2 g-sm-3 g-xs-3 justify-left">
                  <span class="country__name-short">POL</span>
                </div>
                <div class="gender"><div class="gender__inner"><div class="gender__item gender__item_w bold">W</div></div></div>
              </div>
            </a>
            <a class="table-row" href="https://www.fis-ski.com/DB/general/athlete-biography.html?sectorcode=JP&amp;competitorid=333333">
              <div class="container g-row pl-xs-0_4">
                <div class="g-lg-3 g-md-4 g-sm-4 g-xs-5 justify-left flex-sm-wrap flex-xs-wrap">
                  <div class="g-lg g-md g-sm-24 g-xs-24 justify-left"><div class="clip-xs">Active</div></div>
                  <div class="g-lg g-md g-sm-24 g-xs-24 justify-left">9999</div>
                </div>
                <div class="g-lg g-md g-sm g-xs justify-left flex-sm-wrap flex-xs-wrap">OTHER Nation</div>
                <div class="g-lg-1 g-md-2 g-sm-3 g-xs-3 justify-left">
                  <span class="country__name-short">GER</span>
                </div>
                <div class="gender"><div class="gender__inner"><div class="gender__item gender__item_m bold">M</div></div></div>
              </div>
            </a>
            """;

        var parsed = FisHtmlParser.ParseActiveBiographies(html, "POL");
        Assert.Single(parsed);
        Assert.Equal(220865, parsed[0].CompetitorId);
        Assert.Equal("8056", parsed[0].FisCode);
        Assert.Equal("AMILKIEWICZ Tymoteusz", parsed[0].FullName);
        Assert.Equal("POL", parsed[0].Nation);
        Assert.False(parsed[0].InCoreRoster);
        Assert.Null(parsed[0].WorldCupRank);
        Assert.Equal(0, parsed[0].WorldCupPoints);
    }

    [Fact]
    public void SqliteRepository_SeparatesCoreAndExtendedAthletesAndSavesPredictions()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"typer_ext_test_{Guid.NewGuid():N}.db");
        try
        {
            var repo = new SqliteRepository(tempDb);
            repo.Initialize();

            // Upsert a core WC jumper and verify re-upserting with InCoreRoster=false keeps core flag and WC stats
            var corePol = new AthleteRecord(239625, "8585", "TOMASIAK Kacper", "POL", 14, 202, InCoreRoster: true);
            var extExistingPol = new AthleteRecord(239625, "8585", "TOMASIAK Kacper", "POL", null, 0, InCoreRoster: false);
            var extNewPol = new AthleteRecord(220865, "8056", "AMILKIEWICZ Tymoteusz", "POL", null, 0, InCoreRoster: false);
            repo.UpsertAthletes([corePol], overwriteWcStats: true);
            repo.UpsertAthletes([extExistingPol, extNewPol], overwriteWcStats: false);

            var polAll = repo.GetAthletesByNation("pol");
            Assert.Contains(polAll, a => a.CompetitorId == 239625 && a.InCoreRoster && a.WorldCupRank == 14 && a.WorldCupPoints == 202);
            Assert.Contains(polAll, a => a.CompetitorId == 220865 && !a.InCoreRoster);

            // Default picker excludes extended athlete unless explicitly included
            var defaultPicker = repo.GetPickerAthletes();
            Assert.DoesNotContain(defaultPicker, a => a.CompetitorId == 220865);

            var pickerWithPicked = repo.GetPickerAthletes([220865]);
            Assert.Contains(pickerWithPicked, a => a.CompetitorId == 220865);

            // Nation sync timestamp round-trip
            Assert.Null(repo.GetNationRosterSyncTime("POL"));
            var syncTime = new DateTimeOffset(2026, 12, 25, 8, 0, 0, TimeSpan.Zero);
            repo.RecordNationRosterSync("POL", 60, syncTime);
            Assert.Equal(syncTime, repo.GetNationRosterSyncTime("pol"));

            // Saving a qualification prediction with an extended athlete works
            var user = repo.CreateUser("tester", "Tester", PasswordHasher.HashPassword("secret123"));
            Assert.NotNull(user);
            repo.SaveUserPredictions(user!.Id, "oberstdorf-quali", [220865], DateTimeOffset.UtcNow);
            var saved = repo.GetUserPredictions(user.Id, "oberstdorf-quali");
            Assert.Single(saved);
            Assert.Equal(220865, saved[0].CompetitorId);
        }
        finally
        {
            if (File.Exists(tempDb)) File.Delete(tempDb);
            if (File.Exists(tempDb + "-wal")) File.Delete(tempDb + "-wal");
            if (File.Exists(tempDb + "-shm")) File.Delete(tempDb + "-shm");
        }
    }

    [Fact]
    public void FisHtmlParser_ParseEventSchedule_ExtractsGenderCategoryAndFiltersWomenAndTeam()
    {
        const string html = """
            <div class="table-row">
              <a href="https://www.fis-ski.com/DB/general/results.html?sectorcode=JP&amp;raceid=7842">
                <span class="status__item" title="Not cancelled">C</span>
              </a>
              <div class="timezone-date" data-date="2027-01-05" data-time="14:00" data-timezone="Europe/Vienna" data-iso-date="2027-01-05T14:00:00+01:00"></div>
              <a href="https://www.fis-ski.com/DB/general/results.html?sectorcode=JP&amp;raceid=7842">0338</a>
              <div class="clip">Individual Large Hill</div>
              <div>WC</div>
              <div class="gender__item gender__item_l">W</div>
            </div>
            <div class="table-row">
              <a href="https://www.fis-ski.com/DB/general/results.html?sectorcode=JP&amp;raceid=8105">
                <span class="status__item" title="Not cancelled">C</span>
              </a>
              <div class="timezone-date" data-date="2027-01-05" data-time="" data-timezone="Europe/Vienna" data-iso-date=""></div>
              <div class="timezone-time" data-date="2027-01-05" data-time="16:30" data-timezone="Europe/Vienna" data-iso-date="2027-01-05T16:30:00+01:00"></div>
              <a href="https://www.fis-ski.com/DB/general/results.html?sectorcode=JP&amp;raceid=8105">0999</a>
              <div class="clip">Individual Large Hill</div>
              <div>WC</div>
              <div class="gender__item gender__item_m">M</div>
            </div>
            <div class="table-row">
              <a href="https://www.fis-ski.com/DB/general/results.html?sectorcode=JP&amp;raceid=8106">
                <span class="status__item" title="Not cancelled">C</span>
              </a>
              <div class="timezone-date" data-date="2027-01-05" data-time="17:00" data-timezone="Europe/Vienna" data-iso-date="2027-01-05T17:00:00+01:00"></div>
              <a href="https://www.fis-ski.com/DB/general/results.html?sectorcode=JP&amp;raceid=8106">1000</a>
              <div class="clip">Team Large Hill</div>
              <div>WC</div>
              <div class="gender__item gender__item_m">M</div>
            </div>
            <div class="table-row">
              <a href="https://www.fis-ski.com/DB/general/results.html?sectorcode=JP&amp;raceid=7839">
                <span class="status__item" title="Cancelled">C</span>
              </a>
              <div class="timezone-date" data-date="2027-01-03" data-time="16:30" data-timezone="Europe/Vienna" data-iso-date="2027-01-03T16:30:00+01:00"></div>
              <a href="https://www.fis-ski.com/DB/general/results.html?sectorcode=JP&amp;raceid=7839">0025</a>
              <div class="clip">Individual Large Hill</div>
              <div>WC</div>
              <div class="gender__item gender__item_m">M</div>
            </div>
            """;

        var items = FisHtmlParser.ParseEventSchedule(html).ToDictionary(i => i.FisRaceId);
        Assert.Equal(4, items.Count);

        Assert.False(items[7842].IsMensIndividualReplacementCandidate); // Women's
        Assert.True(items[8105].IsMensIndividualReplacementCandidate);  // Men's Individual WC
        Assert.Equal(CentralEuropeanTime.FromLocalCet(2027, 1, 5, 16, 30), items[8105].StartsAtUtc);
        Assert.Equal(new DateOnly(2027, 1, 5), items[8105].RaceDateCet);
        Assert.False(items[8106].IsMensIndividualReplacementCandidate); // Team event
        Assert.True(items[7839].IsCancelled);
    }

    [Fact]
    public void WeatherScenarios_PostponementCancellationReplacementAndOverallFinalization()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"typer_weather_test_{Guid.NewGuid():N}.db");
        try
        {
            var repo = new SqliteRepository(tempDb);
            repo.Initialize();

            // 1a. Date-only postponement of Oberstdorf quali (keeps 17:45 CET) also shifts overall deadline
            FisSyncService.SyncHillScheduleItems(repo, 63030, [
                new ParsedScheduleItem(7828, null, new DateOnly(2026, 12, 29), "0328", false, "M", "QUA", "Individual Large Hill Qualification")
            ]);
            var shiftedTime = CentralEuropeanTime.FromLocalCet(2026, 12, 29, 17, 45);
            Assert.Equal(shiftedTime, repo.GetEventById("oberstdorf-quali")!.StartsAtUtc);
            Assert.Equal(shiftedTime, repo.GetEventById("overall")!.StartsAtUtc);

            // 1b. Full timestamp postponement updates exact hour/minute too
            var newExactTime = CentralEuropeanTime.FromLocalCet(2026, 12, 29, 13, 30);
            FisSyncService.SyncHillScheduleItems(repo, 63030, [
                new ParsedScheduleItem(7828, newExactTime, new DateOnly(2026, 12, 29), "0328", false, "M", "QUA", "Individual Large Hill Qualification")
            ]);
            Assert.Equal(newExactTime, repo.GetEventById("oberstdorf-quali")!.StartsAtUtc);
            Assert.Equal(newExactTime, repo.GetEventById("overall")!.StartsAtUtc);

            // 2. Cancel Innsbruck competition (7839)
            FisSyncService.SyncHillScheduleItems(repo, 63032, [
                new ParsedScheduleItem(7839, null, new DateOnly(2027, 1, 3), "0025", true, "M", "WC", "Individual Large Hill")
            ]);
            Assert.Equal(EventStatus.Cancelled, repo.GetEventById("innsbruck-comp")!.Status);

            // 3. Bischofshofen gets Women's race (ignored) + Men's replacement competition (8105) on Jan 5 16:30 CET
            var added = FisSyncService.SyncHillScheduleItems(repo, 63033, [
                new ParsedScheduleItem(7842, CentralEuropeanTime.FromLocalCet(2027, 1, 5, 14, 0), new DateOnly(2027, 1, 5), "0338", false, "W", "WC", "Individual Large Hill"),
                new ParsedScheduleItem(8105, CentralEuropeanTime.FromLocalCet(2027, 1, 5, 16, 30), new DateOnly(2027, 1, 5), "0999", false, "M", "WC", "Individual Large Hill")
            ]);
            Assert.Equal(1, added);

            var all = repo.GetAllEvents();
            Assert.Equal(10, all.Count);
            var replacement = repo.GetEventById("bischofshofen-comp-8105");
            Assert.NotNull(replacement);
            Assert.Equal("Bischofshofen · Konkurs dodatkowy HS142", replacement!.Title);
            Assert.Equal(EventType.Competition, replacement.EventType);

            // Replacement on Jan 5 16:30 appears chronologically before Jan 6 bischofshofen-comp
            var bisEvents = all.Where(e => e.HillOrder == 4).ToList();
            Assert.Equal(3, bisEvents.Count);
            Assert.Equal("bischofshofen-comp-8105", bisEvents[0].Id);
            Assert.Equal("bischofshofen-quali", bisEvents[1].Id);
            Assert.Equal("bischofshofen-comp", bisEvents[2].Id);

            // 4. Overall finalization requires every Competition (including replacement) to be Official or Cancelled, even if bischofshofen-comp is Cancelled
            var now = DateTimeOffset.UtcNow;
            repo.UpdateEventStatus("oberstdorf-comp", EventStatus.Official, now);
            repo.UpdateEventStatus("gapa-comp", EventStatus.Official, now);
            Assert.False(FisSyncService.IsTournamentComplete(repo.GetAllEvents()));

            repo.UpdateEventStatus("bischofshofen-comp", EventStatus.Cancelled, now);
            Assert.False(FisSyncService.IsTournamentComplete(repo.GetAllEvents())); // replacement still Upcoming

            repo.UpdateEventStatus("bischofshofen-comp-8105", EventStatus.Official, now);
            Assert.True(FisSyncService.IsTournamentComplete(repo.GetAllEvents()));
        }
        finally
        {
            if (File.Exists(tempDb)) File.Delete(tempDb);
            if (File.Exists(tempDb + "-wal")) File.Delete(tempDb + "-wal");
            if (File.Exists(tempDb + "-shm")) File.Delete(tempDb + "-shm");
        }
    }

    private sealed class FakeGoogleSheetsClient : IGoogleSheetsClient
    {
        public Dictionary<string, Dictionary<string, List<List<string>>>> Sheets { get; } = new(StringComparer.Ordinal);

        public Task EnsureTabsExistAsync(string spreadsheetId, IReadOnlyList<string> requiredTabs, CancellationToken ct)
        {
            if (!Sheets.TryGetValue(spreadsheetId, out var tabs))
            {
                tabs = new Dictionary<string, List<List<string>>>(StringComparer.Ordinal);
                Sheets[spreadsheetId] = tabs;
            }

            foreach (var t in requiredTabs)
            {
                tabs.TryAdd(t, []);
            }

            return Task.CompletedTask;
        }

        public Task<Dictionary<string, List<List<string>>>> ReadTabsAsync(string spreadsheetId, IReadOnlyList<string> tabTitles, CancellationToken ct)
        {
            var result = new Dictionary<string, List<List<string>>>(StringComparer.Ordinal);
            Sheets.TryGetValue(spreadsheetId, out var tabs);
            foreach (var t in tabTitles)
            {
                result[t] = tabs is not null && tabs.TryGetValue(t, out var rows)
                    ? rows.Select(r => new List<string>(r)).ToList()
                    : [];
            }

            return Task.FromResult(result);
        }

        public Task WriteTabsAsync(string spreadsheetId, IReadOnlyDictionary<string, List<List<string>>> rowsByTab, CancellationToken ct)
        {
            if (!Sheets.TryGetValue(spreadsheetId, out var tabs))
            {
                tabs = new Dictionary<string, List<List<string>>>(StringComparer.Ordinal);
                Sheets[spreadsheetId] = tabs;
            }

            foreach (var (tab, rows) in rowsByTab)
            {
                tabs[tab] = rows.Select(r => new List<string>(r)).ToList();
            }

            return Task.CompletedTask;
        }
    }

    private static string TempDbPath(string prefix) =>
        Path.Combine(Path.GetTempPath(), $"{prefix}_{Guid.NewGuid():N}.db");

    private static void CleanupDb(string path)
    {
        if (File.Exists(path)) File.Delete(path);
        if (File.Exists(path + "-wal")) File.Delete(path + "-wal");
        if (File.Exists(path + "-shm")) File.Delete(path + "-shm");
    }

    [Fact]
    public async Task GoogleSheetsBackup_SeparatesPublicShareableBackupFromPrivateUsersSheet()
    {
        var dbPath = TempDbPath("typer_gs_sep");
        try
        {
            var repo = new SqliteRepository(dbPath);
            repo.Initialize();

            var hash = PasswordHasher.HashPassword("supersecret123");
            var user = repo.CreateUser("dawid", "Dawid", hash)!;
            var firstAthleteId = repo.GetAllAthletes()[0].CompetitorId;
            repo.SaveUserPredictions(user.Id, "oberstdorf-quali", [firstAthleteId], DateTimeOffset.UtcNow);

            var fakeClient = new FakeGoogleSheetsClient();
            var opts = new GoogleSheetsBackupOptions("main-sheet", "users-sheet", TimeSpan.FromMinutes(30));
            var service = new GoogleSheetsBackupService(repo, fakeClient, opts, NullLogger<GoogleSheetsBackupService>.Instance);

            await service.ExportNowAsync();

            var mainTabs = fakeClient.Sheets["main-sheet"];
            Assert.Contains("Klasyfikacja", mainTabs.Keys);
            Assert.Contains("Typy", mainTabs.Keys);
            Assert.Contains("Wyniki_FIS", mainTabs.Keys);
            Assert.Contains("Wydarzenia", mainTabs.Keys);
            Assert.DoesNotContain("Uzytkownicy", mainTabs.Keys);

            // Ensure no password hash appears anywhere in the shareable backup spreadsheet
            foreach (var (_, rows) in mainTabs)
            {
                foreach (var row in rows)
                {
                    Assert.DoesNotContain(row, cell => cell.Contains(hash, StringComparison.Ordinal));
                }
            }

            var privateTabs = fakeClient.Sheets["users-sheet"];
            Assert.Single(privateTabs);
            Assert.Contains("Uzytkownicy", privateTabs.Keys);
            Assert.Equal(2, privateTabs["Uzytkownicy"].Count);
            Assert.Contains(privateTabs["Uzytkownicy"][1], cell => cell == hash);
        }
        finally
        {
            CleanupDb(dbPath);
        }
    }

    [Fact]
    public async Task GoogleSheetsBackup_FreshDatabaseRestoresCompletelyFromSheets()
    {
        var sourceDb = TempDbPath("typer_gs_src");
        var freshDb = TempDbPath("typer_gs_fresh");
        try
        {
            var srcRepo = new SqliteRepository(sourceDb);
            srcRepo.Initialize();

            var hash = PasswordHasher.HashPassword("pw123456");
            var user = srcRepo.CreateUser("ania", "Ania", hash)!;

            // Add an extended ("WIĘCEJ") athlete and a replacement competition
            var extendedAthlete = new AthleteRecord(999101, "9991", "EXTRA Jumper", "POL", null, 0, InCoreRoster: false);
            srcRepo.UpsertAthletes([extendedAthlete], overwriteWcStats: false);
            var replacement = new TournamentEvent(
                "bischofshofen-comp-8105", 63033, 8105, "0999", EventType.Competition, 4, 10,
                "Bischofshofen", "AUT", "Paul-Ausserleitner-Schanze HS142",
                "Bischofshofen · Konkurs dodatkowy HS142",
                CentralEuropeanTime.FromLocalCet(2027, 1, 5, 16, 30), EventStatus.Upcoming,
                new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero));
            srcRepo.InsertDiscoveredEvent(replacement);

            var pickTime = new DateTimeOffset(2026, 12, 27, 15, 30, 0, TimeSpan.Zero);
            srcRepo.SaveUserPredictions(user.Id, "oberstdorf-quali", [999101], pickTime);

            var resultsTime = new DateTimeOffset(2026, 12, 28, 19, 0, 0, TimeSpan.Zero);
            var qualiResults = new List<(AthleteRecord Athlete, int Rank, string PointsText)>
            {
                (extendedAthlete, 2, "142.5") // 9 pts
            };
            srcRepo.SaveEventResults("oberstdorf-quali", qualiResults, EventStatus.Official, resultsTime);

            var fakeClient = new FakeGoogleSheetsClient();
            var opts = new GoogleSheetsBackupOptions("main-sheet", "users-sheet", TimeSpan.FromMinutes(30));
            var srcService = new GoogleSheetsBackupService(srcRepo, fakeClient, opts, NullLogger<GoogleSheetsBackupService>.Instance);
            await srcService.ExportNowAsync();

            // Restore into a completely fresh SQLite DB
            var freshRepo = new SqliteRepository(freshDb);
            freshRepo.Initialize();
            var freshService = new GoogleSheetsBackupService(freshRepo, fakeClient, opts, NullLogger<GoogleSheetsBackupService>.Instance);
            await freshService.ReconcileAsync();

            var restoredUser = freshRepo.GetUserByUsername("ania");
            Assert.NotNull(restoredUser);
            Assert.True(PasswordHasher.VerifyPassword("pw123456", restoredUser!.PasswordHash));

            Assert.NotNull(freshRepo.GetEventById("bischofshofen-comp-8105"));
            var restoredPicks = freshRepo.GetUserPredictions(restoredUser.Id, "oberstdorf-quali");
            Assert.Single(restoredPicks);
            Assert.Equal(999101, restoredPicks[0].CompetitorId);
            Assert.Equal(pickTime, restoredPicks[0].UpdatedAtUtc);

            var lb = ScoringEngine.BuildLeaderboard(
                freshRepo.GetAllUsers(),
                freshRepo.GetAllEvents(),
                freshRepo.GetAllResultsByEvent(),
                freshRepo.GetAllPredictions());
            Assert.Single(lb);
            Assert.Equal(9, lb[0].OfficialPoints);
        }
        finally
        {
            CleanupDb(sourceDb);
            CleanupDb(freshDb);
        }
    }

    [Fact]
    public async Task GoogleSheetsBackup_BidirectionalReconciliation_MergesNewerDataAndEvensUpBothSides()
    {
        var remoteDb = TempDbPath("typer_gs_remote");
        var localDb = TempDbPath("typer_gs_local");
        try
        {
            var t1 = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
            var t2 = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
            var t3 = new DateTimeOffset(2026, 12, 26, 14, 0, 0, TimeSpan.Zero);

            var remoteRepo = new SqliteRepository(remoteDb);
            remoteRepo.Initialize();
            var localRepo = new SqliteRepository(localDb);
            localRepo.Initialize();

            var athletes = remoteRepo.GetAllAthletes().Take(4).ToList();
            var a1 = athletes[0];
            var a2 = athletes[1];
            var a3 = athletes[2];
            var a4 = athletes[3];

            // Seed Remote (exported to Sheets): UserA newer pick (a2 @ t3), UserB older pick (a1 @ t1), extra UserC, Hill 1 (oberstdorf-quali) newer Official results @ t3
            var rUserA = remoteRepo.UpsertReconciledUser("userA", "User A", PasswordHasher.HashPassword("pwA12345"), t1, t1);
            var rUserB = remoteRepo.UpsertReconciledUser("userB", "User B", PasswordHasher.HashPassword("pwB12345"), t1, t1);
            remoteRepo.UpsertReconciledUser("userC", "User C", PasswordHasher.HashPassword("pwC12345"), t1, t2);
            remoteRepo.SaveUserPredictions(rUserA.Id, "oberstdorf-quali", [a2.CompetitorId], t3);
            remoteRepo.SaveUserPredictions(rUserB.Id, "oberstdorf-quali", [a1.CompetitorId], t1);
            remoteRepo.SaveEventResults("oberstdorf-quali", [(a2, 1, "150.0")], EventStatus.Official, t3);

            var fakeClient = new FakeGoogleSheetsClient();
            var opts = new GoogleSheetsBackupOptions("main-sheet", "users-sheet", TimeSpan.FromMinutes(30));
            await new GoogleSheetsBackupService(remoteRepo, fakeClient, opts, NullLogger<GoogleSheetsBackupService>.Instance).ExportNowAsync();

            // Seed Local SQLite: UserA older pick (a1 @ t1), UserB newer pick (a3 @ t3), extra UserD, Hill 2 (gapa-quali) Official results @ t2
            var lUserA = localRepo.UpsertReconciledUser("userA", "User A", PasswordHasher.HashPassword("pwA12345"), t1, t1);
            var lUserB = localRepo.UpsertReconciledUser("userB", "User B", PasswordHasher.HashPassword("pwB12345"), t1, t1);
            localRepo.UpsertReconciledUser("userD", "User D", PasswordHasher.HashPassword("pwD12345"), t1, t2);
            localRepo.SaveUserPredictions(lUserA.Id, "oberstdorf-quali", [a1.CompetitorId], t1);
            localRepo.SaveUserPredictions(lUserB.Id, "oberstdorf-quali", [a3.CompetitorId], t3);
            localRepo.SaveEventResults("oberstdorf-quali", [(a1, 1, "140.0")], EventStatus.Official, t1);
            localRepo.SaveEventResults("gapa-quali", [(a4, 1, "148.0")], EventStatus.Official, t2);

            var localService = new GoogleSheetsBackupService(localRepo, fakeClient, opts, NullLogger<GoogleSheetsBackupService>.Instance);
            await localService.ReconcileAsync();

            // Verify SQLite converged to newest state
            var finalUsers = localRepo.GetAllUsers().Select(u => u.Username).OrderBy(x => x).ToList();
            Assert.Equal(["userA", "userB", "userC", "userD"], finalUsers);

            var userAPick = localRepo.GetUserPredictions(lUserA.Id, "oberstdorf-quali").Single();
            var userBPick = localRepo.GetUserPredictions(lUserB.Id, "oberstdorf-quali").Single();
            Assert.Equal(a2.CompetitorId, userAPick.CompetitorId); // Sheet won (t3 > t1)
            Assert.Equal(a3.CompetitorId, userBPick.CompetitorId); // Local won (t3 > t1)

            Assert.Equal(a2.CompetitorId, localRepo.GetEventResults("oberstdorf-quali").Single().CompetitorId); // Sheet won (t3 > t1)
            Assert.Equal(a4.CompetitorId, localRepo.GetEventResults("gapa-quali").Single().CompetitorId);       // Local kept

            // Verify Sheets were updated ("evened up") with UserD, UserB's newer pick, and gapa-quali results
            var sheetUsers = fakeClient.Sheets["users-sheet"]["Uzytkownicy"].Skip(1).Select(r => r[0]).OrderBy(x => x).ToList();
            Assert.Equal(["userA", "userB", "userC", "userD"], sheetUsers);

            var sheetPicks = fakeClient.Sheets["main-sheet"]["Typy"].Skip(1).ToList();
            Assert.Contains(sheetPicks, r => r[2] == "userA" && r[5] == a2.CompetitorId.ToString());
            Assert.Contains(sheetPicks, r => r[2] == "userB" && r[5] == a3.CompetitorId.ToString());

            var sheetResults = fakeClient.Sheets["main-sheet"]["Wyniki_FIS"].Skip(1).ToList();
            Assert.Contains(sheetResults, r => r[0] == "oberstdorf-quali" && r[4] == a2.CompetitorId.ToString());
            Assert.Contains(sheetResults, r => r[0] == "gapa-quali" && r[4] == a4.CompetitorId.ToString());
        }
        finally
        {
            CleanupDb(remoteDb);
            CleanupDb(localDb);
        }
    }

    [Fact]
    public void GoogleServiceAccountJwt_CreatesValidRs256SignedAssertion()
    {
        using var rsa = RSA.Create(2048);
        var privateKeyPem = rsa.ExportPkcs8PrivateKeyPem();

        var jwt = GoogleAuthTokenProvider.CreateServiceAccountJwt(
            "typer@example.iam.gserviceaccount.com",
            privateKeyPem,
            "https://oauth2.googleapis.com/token",
            new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero));

        var parts = jwt.Split('.');
        Assert.Equal(3, parts.Length);

        var signedData = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
        var sigB64 = parts[2].Replace('-', '+').Replace('_', '/');
        sigB64 = sigB64.PadRight(sigB64.Length + (4 - sigB64.Length % 4) % 4, '=');
        var sigBytes = Convert.FromBase64String(sigB64);

        Assert.True(rsa.VerifyData(signedData, sigBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Theory]
    [InlineData("calendar", false)]
    [InlineData("leaderboard", false)]
    [InlineData("rules", false)]
    [InlineData("calendar", true)]
    [InlineData("leaderboard", true)]
    [InlineData("rules", true)]
    public void LayoutView_ShowsLoggedOutToastWhenAnonymousOutsideAuth(string activeTab, bool isHtmx)
    {
        var html = LayoutView.RenderPage(
            pageTitle: "Test",
            activeTab: activeTab,
            currentUser: null,
            latestSync: null,
            mainHtml: "<div>body</div>",
            isHtmxRequest: isHtmx);

        Assert.Contains("id=\"toast-logged-out\"", html);
        Assert.Contains("Jesteś wylogowany.", html);
        Assert.Contains("Zaloguj się", html);
        Assert.Contains("href=\"/auth\"", html);
        if (isHtmx)
        {
            Assert.Contains("hx-swap-oob=\"true\"", html);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LayoutView_HidesLoggedOutToastOnAuthPageAndClearsOnHtmx(bool isHtmx)
    {
        var html = LayoutView.RenderPage(
            pageTitle: "Logowanie",
            activeTab: "auth",
            currentUser: null,
            latestSync: null,
            mainHtml: "<div>auth</div>",
            isHtmxRequest: isHtmx);

        Assert.DoesNotContain("id=\"toast-logged-out\"", html);
        Assert.Contains("id=\"toast-container\"", html);
        if (isHtmx)
        {
            Assert.Contains("hx-swap-oob=\"true\"", html);
            Assert.Contains("<div id=\"toast-container\" hx-swap-oob=\"true\"", html);
        }
    }

    [Fact]
    public void LayoutView_HidesLoggedOutToastWhenAuthenticated()
    {
        var user = new UserRecord(1, "tata", "Tata", "hash", DateTimeOffset.UtcNow);
        var html = LayoutView.RenderPage(
            pageTitle: "Test",
            activeTab: "calendar",
            currentUser: user,
            latestSync: null,
            mainHtml: "<div>body</div>",
            isHtmxRequest: false);

        Assert.DoesNotContain("id=\"toast-logged-out\"", html);
    }

    [Fact]
    public void LayoutView_BuildToastContainer_StacksNoticeAndLoggedOutToast()
    {
        var html = LayoutView.BuildToastContainer(
            currentUser: null,
            activeTab: "calendar",
            toastMessage: "Zsynchronizowano wyniki FIS.",
            toastIsError: false,
            includeOob: false);

        Assert.Contains("Zsynchronizowano wyniki FIS.", html);
        Assert.Contains("id=\"toast-logged-out\"", html);
        Assert.Contains("Jesteś wylogowany.", html);
        Assert.True(html.IndexOf("Zsynchronizowano wyniki FIS.", StringComparison.Ordinal)
                    < html.IndexOf("id=\"toast-logged-out\"", StringComparison.Ordinal));
    }
}
