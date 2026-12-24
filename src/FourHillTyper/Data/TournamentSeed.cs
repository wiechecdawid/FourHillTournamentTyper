using FourHillTyper.Models;
using FourHillTyper.Services;

namespace FourHillTyper.Data;

public static class TournamentSeed
{
    /// <summary>
    /// Official 75th FIS Four Hills Tournament (2026/2027, seasoncode=2027) Men's calendar and FIS IDs.
    /// Overall Tournament Top 10 locks before the 1st qualification in Oberstdorf (28 Dec 2026, 17:45 CET).
    /// </summary>
    public static IReadOnlyList<TournamentEvent> GetDefaultEvents()
    {
        var oberstdorfQualiUtc = CentralEuropeanTime.FromLocalCet(2026, 12, 28, 17, 45);

        return
        [
            new TournamentEvent(
                Id: "overall",
                FisEventId: 63102,
                FisRaceId: 7913,
                FisCodex: "0062",
                EventType: EventType.Overall,
                HillOrder: 0,
                SortOrder: 0,
                Venue: "Four Hills Tournament",
                Country: "FIS",
                HillName: "75th Vierschanzentournee · Overall Standings",
                Title: "Klasyfikacja Turnieju — Top 10",
                StartsAtUtc: oberstdorfQualiUtc,
                Status: EventStatus.Upcoming,
                LastSyncedAtUtc: null),

            new TournamentEvent(
                Id: "oberstdorf-quali",
                FisEventId: 63030,
                FisRaceId: 7828,
                FisCodex: "0328",
                EventType: EventType.Qualification,
                HillOrder: 1,
                SortOrder: 1,
                Venue: "Oberstdorf",
                Country: "GER",
                HillName: "Schattenbergschanze HS137",
                Title: "Oberstdorf · Kwalifikacje",
                StartsAtUtc: oberstdorfQualiUtc,
                Status: EventStatus.Upcoming,
                LastSyncedAtUtc: null),

            new TournamentEvent(
                Id: "oberstdorf-comp",
                FisEventId: 63030,
                FisRaceId: 7830,
                FisCodex: "0330",
                EventType: EventType.Competition,
                HillOrder: 1,
                SortOrder: 2,
                Venue: "Oberstdorf",
                Country: "GER",
                HillName: "Schattenbergschanze HS137",
                Title: "Oberstdorf · Konkurs indywidualny HS137",
                StartsAtUtc: CentralEuropeanTime.FromLocalCet(2026, 12, 29, 16, 30),
                Status: EventStatus.Upcoming,
                LastSyncedAtUtc: null),

            new TournamentEvent(
                Id: "gapa-quali",
                FisEventId: 63031,
                FisRaceId: 7832,
                FisCodex: "0332",
                EventType: EventType.Qualification,
                HillOrder: 2,
                SortOrder: 3,
                Venue: "Garmisch-Partenkirchen",
                Country: "GER",
                HillName: "Große Olympiaschanze HS142",
                Title: "Garmisch-Partenkirchen · Kwalifikacje",
                StartsAtUtc: CentralEuropeanTime.FromLocalCet(2026, 12, 31, 16, 30),
                Status: EventStatus.Upcoming,
                LastSyncedAtUtc: null),

            new TournamentEvent(
                Id: "gapa-comp",
                FisEventId: 63031,
                FisRaceId: 7835,
                FisCodex: "0335",
                EventType: EventType.Competition,
                HillOrder: 2,
                SortOrder: 4,
                Venue: "Garmisch-Partenkirchen",
                Country: "GER",
                HillName: "Große Olympiaschanze HS142",
                Title: "Garmisch-Partenkirchen · Konkurs noworoczny HS142",
                StartsAtUtc: CentralEuropeanTime.FromLocalCet(2027, 1, 1, 16, 30),
                Status: EventStatus.Upcoming,
                LastSyncedAtUtc: null),

            new TournamentEvent(
                Id: "innsbruck-quali",
                FisEventId: 63032,
                FisRaceId: 7837,
                FisCodex: "0337",
                EventType: EventType.Qualification,
                HillOrder: 3,
                SortOrder: 5,
                Venue: "Innsbruck",
                Country: "AUT",
                HillName: "Bergiselschanze HS128",
                Title: "Innsbruck · Kwalifikacje",
                StartsAtUtc: CentralEuropeanTime.FromLocalCet(2027, 1, 2, 17, 45),
                Status: EventStatus.Upcoming,
                LastSyncedAtUtc: null),

            new TournamentEvent(
                Id: "innsbruck-comp",
                FisEventId: 63032,
                FisRaceId: 7839,
                FisCodex: "0339",
                EventType: EventType.Competition,
                HillOrder: 3,
                SortOrder: 6,
                Venue: "Innsbruck",
                Country: "AUT",
                HillName: "Bergiselschanze HS128",
                Title: "Innsbruck · Konkurs na Bergisel HS128",
                StartsAtUtc: CentralEuropeanTime.FromLocalCet(2027, 1, 3, 16, 30),
                Status: EventStatus.Upcoming,
                LastSyncedAtUtc: null),

            new TournamentEvent(
                Id: "bischofshofen-quali",
                FisEventId: 63033,
                FisRaceId: 7841,
                FisCodex: "0341",
                EventType: EventType.Qualification,
                HillOrder: 4,
                SortOrder: 7,
                Venue: "Bischofshofen",
                Country: "AUT",
                HillName: "Paul-Ausserleitner-Schanze HS142",
                Title: "Bischofshofen · Kwalifikacje",
                StartsAtUtc: CentralEuropeanTime.FromLocalCet(2027, 1, 5, 16, 40),
                Status: EventStatus.Upcoming,
                LastSyncedAtUtc: null),

            new TournamentEvent(
                Id: "bischofshofen-comp",
                FisEventId: 63033,
                FisRaceId: 7843,
                FisCodex: "0343",
                EventType: EventType.Competition,
                HillOrder: 4,
                SortOrder: 8,
                Venue: "Bischofshofen",
                Country: "AUT",
                HillName: "Paul-Ausserleitner-Schanze HS142",
                Title: "Bischofshofen · Finał Trzech Króli HS142",
                StartsAtUtc: CentralEuropeanTime.FromLocalCet(2027, 1, 6, 16, 30),
                Status: EventStatus.Upcoming,
                LastSyncedAtUtc: null)
        ];
    }

    /// <summary>
    /// Fallback baseline 2026/2027 Men's World Cup athletes (real FIS competitor IDs)
    /// so the app is immediately usable offline before the first background FIS sync completes.
    /// </summary>
    public static IReadOnlyList<AthleteRecord> GetFallbackAthletes() =>
    [
        new(229566, "", "EMBACHER Stephan", "AUT", 1, 666),
        new(174872, "", "LINDVIK Marius", "NOR", 2, 523),
        new(209633, "", "ORTNER Maximilian", "AUT", 3, 430),
        new(194909, "", "NIKAIDO Ren", "JPN", 4, 428),
        new(204073, "", "ZIMMERMANN Raffael", "AUT", 5, 391),
        new(155620, "", "KOBAYASHI Ryoyu", "JPN", 6, 375),
        new(197640, "", "HOERL Jan", "AUT", 7, 374),
        new(162711, "", "LANISEK Anze", "SLO", 8, 325),
        new(253455, "", "LANGMO Isak Andreas", "NOR", 9, 320),
        new(219184, "", "SUNDAL Kristoffer Eriksen", "NOR", 10, 288),
        new(196759, "", "TSCHOFENIG Daniel", "AUT", 11, 277),
        new(128447, "", "AIGNER Clemens", "AUT", 12, 268),
        new(182595, "", "HAUSWIRTH Sandro", "SUI", 13, 222),
        new(239625, "", "TOMASIAK Kacper", "POL", 14, 202),
        new(124118, "", "DESCHWANDEN Gregor", "SUI", 14, 202),
        new(180709, "", "GRANERUD Halvor Egner", "NOR", 16, 195),
        new(160506, "", "NAKAMURA Naoki", "JPN", 17, 183),
        new(186516, "", "PREVC Domen", "SLO", 18, 139),
        new(181027, "", "AIGRO Artti", "EST", 19, 138),
        new(204197, "", "IMHOF Remo", "SUI", 20, 132),
        new(196090, "", "RAIMUND Philipp", "GER", 21, 130),
        new(99976, "", "PASCHKE Pius", "GER", 22, 97),
        new(182547, "", "AALTO Antti", "FIN", 23, 73),
        new(212387, "", "FOUBERT Valentin", "FRA", 24, 64),
        new(104161, "", "KOUDELKA Roman", "CZE", 25, 60),
        new(261496, "", "COLBY Jason", "USA", 26, 57),
        new(173399, "", "BICKNER Kevin", "USA", 27, 54),
        new(174244, "", "WELLINGER Andreas", "GER", 27, 54),
        new(147549, "", "FORFANG Johann Andre", "NOR", 29, 53),
        new(149215, "", "SATO Yukiya", "JPN", 30, 48),
        new(182407, "", "WASEK Pawel", "POL", 30, 48),
        new(128286, "", "KRAFT Stefan", "AUT", 32, 46),
        new(188590, "", "ZAJC Timi", "SLO", 34, 42),
        new(111930, "", "ZOGRAFSKI Vladimir", "BUL", 35, 41),
        new(128621, "", "GEIGER Karl", "GER", 48, 3),
        new(17013, "", "FETTNER Manuel", "AUT", null, 0),
        new(73228, "", "STOCH Kamil", "POL", null, 0),
        new(73232, "", "ZYLA Piotr", "POL", null, 0),
        new(111251, "", "KUBACKI Dawid", "POL", null, 0)
    ];
}
