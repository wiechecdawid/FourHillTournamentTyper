using System.Text;
using System.Text.Json;
using FourHillTyper.Models;
using FourHillTyper.Services;
using static FourHillTyper.Views.HtmlHelpers;

namespace FourHillTyper.Views;

public static class EventDetailView
{
    public static string Render(
        TournamentEvent ev,
        IReadOnlyList<TournamentEvent> allEvents,
        UserRecord? currentUser,
        IReadOnlyList<AthleteRecord> allAthletes,
        IReadOnlyList<PredictionEntry> currentUserPicks,
        IReadOnlyList<PredictionEntry> allEventPredictions,
        IReadOnlyList<UserRecord> allUsers,
        IReadOnlyList<EventResultRow> officialResults,
        DateTimeOffset nowUtc,
        string? inlineNotice = null,
        bool noticeIsError = false)
    {
        var locked = ev.IsLocked(nowUtc);
        var multiplier = ev.EventType == EventType.Overall ? 10 : 1;

        var statusBadge = ev.Status switch
        {
            EventStatus.Official => """<span class="badge badge-official">Oficjalne wyniki FIS</span>""",
            EventStatus.Provisional => """<span class="badge badge-provisional">Tymczasowa klasyfikacja 4HT</span>""",
            EventStatus.Cancelled => """<span class="badge badge-locked">Odwołano</span>""",
            _ when locked => """<span class="badge badge-locked">Zamknięte · Oczekiwanie na oficjalne wyniki FIS</span>""",
            _ => $"""<span class="badge badge-open">Otwarte · zamknięcie {H(CentralEuropeanTime.FormatRelative(ev.StartsAtUtc, nowUtc))}</span>"""
        };

        var sb = new StringBuilder();

        // Top Navigation strip across events
        sb.Append("""
            <div class="mb-5 flex flex-wrap items-center justify-between gap-3">
              <a id="link-back-calendar"
                 href="/"
                 hx-get="/"
                 hx-target="#main-view"
                 hx-push-url="true"
                 class="text-xs font-semibold text-slate-600 hover:text-slate-900 inline-flex items-center gap-1">
                ← Powrót do kalendarza Turnieju
              </a>
              <div class="flex items-center gap-1 overflow-x-auto pb-1">
            """);

        foreach (var item in allEvents)
        {
            var shortLabel = item.Id switch
            {
                "overall" => "Klasyfikacja 10×",
                "oberstdorf-quali" => "OBE Q",
                "oberstdorf-comp" => "OBE",
                "gapa-quali" => "GAP Q",
                "gapa-comp" => "GAP",
                "innsbruck-quali" => "INN Q",
                "innsbruck-comp" => "INN",
                "bischofshofen-quali" => "BIS Q",
                "bischofshofen-comp" => "BIS",
                _ => (item.HillOrder switch
                {
                    1 => "OBE",
                    2 => "GAP",
                    3 => "INN",
                    4 => "BIS",
                    _ => item.Venue
                }) + (item.EventType == EventType.Qualification ? " Q+" : " +")
            };
            var active = item.Id == ev.Id;
            var cancelledStyle = !active && item.Status == EventStatus.Cancelled ? " line-through opacity-70" : "";
            sb.Append($"""
                <a href="/events/{H(item.Id)}"
                   hx-get="/events/{H(item.Id)}"
                   hx-target="#main-view"
                   hx-push-url="true"
                   class="px-2.5 py-1 rounded-md font-mono text-[11px] font-semibold transition-colors {(active ? "bg-slate-900 text-white" : "bg-white border border-slate-200 text-slate-600 hover:bg-slate-100")}{cancelledStyle}">
                  {H(shortLabel)}
                </a>
                """);
        }

        sb.Append("""
              </div>
            </div>
            """);

        // Event Header Card
        var scoringSubtitle = ev.EventType switch
        {
            EventType.Qualification => "Typuj zwycięzcę kwalifikacji · 10 pkt za 1. miejsce, 9 pkt za 2., aż do 1 pkt za 10.",
            EventType.Overall => "Typuj dziesiątkę klasyfikacji Turnieju przed kwalifikacjami w Oberstdorfie · punktacja konkursowa ×10 (maks. 630 pkt).",
            _ => "Typuj dziesiątkę konkursu · dokładne miejsca 10/8/7, 5 (4–6), 3 (7–10) · bonus za komplet 1–3 / 4–6 / 7–10 wynosi +6 / +4 / +1 · maks. 63 pkt."
        };

        sb.Append($"""
            <div class="surface-card p-5 sm:p-6 mb-6">
              <div class="flex flex-wrap items-center justify-between gap-2 mb-2">
                <div class="flex items-center gap-2 text-xs font-semibold text-slate-500 uppercase tracking-wider">
                  <span>{NationFlag(ev.Country)}</span>
                  <span>{H(ev.Venue)}</span>
                  <span>·</span>
                  <span>{H(ev.HillName)}</span>
                </div>
                {statusBadge}
              </div>
              <div class="flex flex-col md:flex-row md:items-end justify-between gap-4">
                <div>
                  <h1 class="text-xl sm:text-2xl font-extrabold tracking-tight text-slate-900">{H(ev.Title)}</h1>
                  <p class="text-sm text-slate-600 mt-1">{H(scoringSubtitle)}</p>
                </div>
                <div class="flex flex-wrap items-center gap-3 shrink-0 text-xs">
                  <div class="px-3 py-1.5 rounded-md bg-slate-50 border border-slate-200 font-mono text-slate-700">
                    Zamknięcie: <span class="font-bold text-slate-900">{H(CentralEuropeanTime.FormatCet(ev.StartsAtUtc))}</span>
                  </div>
                  <a href="{H(ev.FisResultsUrl)}"
                     target="_blank"
                     rel="noopener"
                     class="btn-secondary px-3 py-1.5 text-xs font-mono">
                    Zawody FIS #{ev.FisRaceId} ↗
                  </a>
                </div>
              </div>
            </div>
            """);

        if (!string.IsNullOrWhiteSpace(inlineNotice))
        {
            var noticeStyle = noticeIsError
                ? "bg-red-50 border-red-200 text-red-900"
                : "bg-emerald-50 border-emerald-200 text-emerald-900";
            sb.Append($"""
                <div class="mb-6 px-4 py-3 rounded-lg border text-sm font-medium {noticeStyle}">
                  {H(inlineNotice)}
                </div>
                """);
        }

        // Section A: User Prediction Builder (if open & logged in) OR Sign-in CTA OR Locked Pick Card
        if (!locked && currentUser is not null)
        {
            sb.Append(RenderPickerSection(ev, allAthletes, currentUserPicks, multiplier));
        }
        else if (!locked && currentUser is null)
        {
            sb.Append("""
                <div class="surface-card p-6 mb-8 flex flex-col sm:flex-row items-start sm:items-center justify-between gap-4">
                  <div>
                    <h2 class="text-base font-bold text-slate-900">Zaloguj się, aby przesłać typ</h2>
                    <p class="text-sm text-slate-600 mt-0.5">Typowanie tego wydarzenia jest otwarte do zaplanowanej godziny startu FIS.</p>
                  </div>
                  <a id="btn-event-signin"
                     href="/auth"
                     hx-get="/auth"
                     hx-target="#main-view"
                     hx-swap="innerHTML show:window:top"
                     hx-push-url="true"
                     class="btn-primary text-sm px-4 py-2 shrink-0">
                    Zaloguj się / Utwórz konto →
                  </a>
                </div>
                """);
        }

        // Section B: Official / Provisional FIS Results (when available)
        if (officialResults.Count > 0)
        {
            sb.Append(RenderOfficialResultsTable(ev, officialResults));
        }

        // Section C: Public League Predictions & Live Scorecards
        sb.Append(RenderPublicLeaguePicks(ev, allUsers, allEventPredictions, officialResults, currentUser));

        return sb.ToString();
    }

    private static string RenderPickerSection(
        TournamentEvent ev,
        IReadOnlyList<AthleteRecord> athletes,
        IReadOnlyList<PredictionEntry> userPicks,
        int multiplier)
    {
        var dtoList = athletes
            .Select(a => new PickerAthleteDto(a.CompetitorId, a.FullName, a.Nation, a.WorldCupRank, a.WorldCupPoints, a.InCoreRoster))
            .ToList();
        var athletesJson = JsonSerializer.Serialize(dtoList, AppJsonContext.Default.ListPickerAthleteDto)
            .Replace("</", "<\\/", StringComparison.Ordinal);

        var initialIdsCsv = string.Join(",", userPicks.OrderBy(p => p.Position).Select(p => p.CompetitorId));
        var primaryNations = new[] { "ALL", "AUT", "GER", "NOR", "SLO", "JPN", "POL", "SUI" };
        var primarySet = new HashSet<string>(primaryNations, StringComparer.Ordinal);
        var standardSecondaryNations = new[]
        {
            "BUL", "CAN", "CZE", "EST", "FIN", "FRA", "ITA", "KAZ", "ROU", "SVK", "TUR", "UKR", "USA"
        };

        var extraNations = standardSecondaryNations
            .Concat(athletes.Select(a => a.Nation.Trim().ToUpperInvariant()))
            .Where(n => n.Length == 3 && !primarySet.Contains(n))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(n => n, StringComparer.Ordinal);

        var allNations = primaryNations.Concat(extraNations);
        var chipsHtml = string.Join("", allNations.Select((nat, idx) =>
            $"""<button type="button" data-nation-filter="{H(nat)}" class="nation-chip {(idx == 0 ? "nation-chip-active" : "")}">{H(nat)}</button>"""));

        var heading = ev.EventType == EventType.Qualification
            ? "Twój typ zwycięzcy kwalifikacji"
            : $"Twoja kolejność: {H(ev.Title)}";

        return $"""
            <section aria-labelledby="heading-picker"
                     class="surface-card p-5 sm:p-6 mb-8"
                     data-typer-picker="1"
                     data-max-picks="{ev.MaxPicks}"
                     data-multiplier="{multiplier}">
              <script type="application/json" data-athletes-json>{athletesJson}</script>

              <form method="post"
                    action="/events/{H(ev.Id)}/predict"
                    hx-post="/events/{H(ev.Id)}/predict"
                    hx-target="#main-view"
                    hx-swap="innerHTML">
                <input type="hidden" name="competitorIds" value="{H(initialIdsCsv)}" />

                <div class="flex flex-wrap items-center justify-between gap-3 pb-4 mb-5 border-b border-slate-200">
                  <div>
                    <h2 id="heading-picker" class="text-base sm:text-lg font-bold text-slate-900">{heading}</h2>
                    <p class="text-xs text-slate-500 mt-0.5">
                      {(ev.MaxPicks == 1
                        ? "Kliknij skoczka po prawej, aby wybrać zwycięzcę kwalifikacji."
                        : "Dotknij lub przeciągnij skoczków, aby ustawić miejsca 1–10. Typy możesz zmieniać do czasu zamknięcia.")}
                    </p>
                  </div>
                  <div class="flex items-center gap-2.5">
                    <span class="font-mono text-xs font-bold text-slate-600 px-2.5 py-1 rounded bg-slate-100" data-filled-count>
                      {userPicks.Count} / {ev.MaxPicks}
                    </span>
                    <button id="btn-clear-picks" type="button" data-clear-picks class="btn-secondary text-xs px-3 py-2">
                      Wyczyść
                    </button>
                    <button id="btn-save-prediction" type="submit" data-submit-picks class="btn-primary text-xs px-4 py-2">
                      Zapisz typ
                    </button>
                  </div>
                </div>

                <div class="grid grid-cols-1 lg:grid-cols-12 gap-6">
                  <div class="lg:col-span-6">
                    <div data-slots-container class="space-y-1.5"></div>
                  </div>

                  <div class="lg:col-span-6 flex flex-col border border-slate-200 rounded-lg bg-slate-50/50 overflow-hidden">
                    <div class="p-3 bg-white border-b border-slate-200 space-y-2.5">
                      <input id="input-athlete-search"
                             type="search"
                             data-athlete-search
                             placeholder="Szukaj skoczka lub kraju (np. Prevc, Kraft, POL)..."
                             class="form-input text-sm py-2" />
                      <div class="flex flex-wrap items-center gap-1">
                        {chipsHtml}
                      </div>
                    </div>
                    <div data-roster-list class="max-h-[430px] overflow-y-auto divide-y divide-slate-100 bg-white"></div>
                  </div>
                </div>
              </form>
            </section>
            """;
    }

    private static string RenderOfficialResultsTable(TournamentEvent ev, IReadOnlyList<EventResultRow> results)
    {
        var label = ev.Status == EventStatus.Provisional
            ? "Tymczasowa klasyfikacja Turnieju Czterech Skoczni FIS (w toku)"
            : "Oficjalne wyniki Top 15 FIS";

        var sb = new StringBuilder();
        sb.Append($"""
            <section aria-labelledby="heading-fis-results" class="surface-card overflow-hidden mb-8">
              <div class="px-5 py-3.5 bg-slate-900 text-white flex items-center justify-between gap-2">
                <h2 id="heading-fis-results" class="text-sm font-bold tracking-tight">{H(label)}</h2>
                <span class="font-mono text-xs text-slate-300">Zaklasyfikowani: {results.Count}</span>
              </div>
              <div class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-px bg-slate-200">
            """);

        foreach (var row in results.Take(15))
        {
            var badgeClass = row.Rank switch
            {
                1 => "slot-badge-gold",
                2 => "slot-badge-silver",
                3 => "slot-badge-bronze",
                <= 10 => "slot-badge-default",
                _ => "bg-slate-100 text-slate-500"
            };

            sb.Append($"""
                <div class="bg-white px-4 py-2.5 flex items-center justify-between gap-2 text-sm">
                  <div class="flex items-center gap-2.5 min-w-0">
                    <span class="slot-badge {badgeClass}">{row.Rank}</span>
                    <span class="nation-tag">{H(row.Nation)}</span>
                    <span class="font-semibold text-slate-900 truncate">{H(row.AthleteName)}</span>
                  </div>
                  <span class="font-mono text-xs font-semibold text-sky-800 shrink-0">{H(row.PointsText)}</span>
                </div>
                """);
        }

        sb.Append("""
              </div>
            </section>
            """);
        return sb.ToString();
    }

    private static string RenderPublicLeaguePicks(
        TournamentEvent ev,
        IReadOnlyList<UserRecord> allUsers,
        IReadOnlyList<PredictionEntry> allEventPredictions,
        IReadOnlyList<EventResultRow> officialResults,
        UserRecord? currentUser)
    {
        var picksByUser = allEventPredictions
            .GroupBy(p => p.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<PredictionEntry>)g.OrderBy(x => x.Position).ToList());

        var usersWithPicks = allUsers
            .Where(u => picksByUser.ContainsKey(u.Id))
            .ToList();

        var sb = new StringBuilder();
        sb.Append($"""
            <section aria-labelledby="heading-league-picks">
              <div class="flex items-baseline justify-between mb-3">
                <h2 id="heading-league-picks" class="text-sm font-bold uppercase tracking-wider text-slate-500">
                  Typy ligi ({usersWithPicks.Count})
                </h2>
                <span class="text-xs text-slate-500">Wszystkie typy graczy są publiczne</span>
              </div>
            """);

        if (usersWithPicks.Count == 0)
        {
            sb.Append("""
                <div class="surface-card p-8 text-center text-sm text-slate-500">
                  Żaden gracz nie przesłał jeszcze typu dla tego wydarzenia.
                </div>
                </section>
                """);
            return sb.ToString();
        }

        var hasResults = officialResults.Count > 0;
        var rankMap = officialResults.ToDictionary(r => r.CompetitorId, r => r.Rank);

        var scoredUsers = usersWithPicks
            .Select(u => (
                User: u,
                Picks: picksByUser[u.Id],
                Score: hasResults ? ScoringEngine.ScoreUserEvent(u, ev, picksByUser[u.Id], rankMap) : null))
            .OrderByDescending(x => x.Score?.TotalPoints ?? -1)
            .ThenByDescending(x => x.Score?.ExactHits ?? 0)
            .ThenBy(x => x.User.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        sb.Append("""<div class="grid grid-cols-1 md:grid-cols-2 gap-4">""");

        foreach (var item in scoredUsers)
        {
            var isMe = currentUser is not null && currentUser.Id == item.User.Id;
            var lastUpdated = item.Picks.Max(p => p.UpdatedAtUtc);
            var headerRight = item.Score is not null
                ? $"""<span class="font-mono font-extrabold text-sm px-2.5 py-1 rounded bg-slate-900 text-white">{item.Score.TotalPoints} pkt</span>"""
                : $"""<span class="font-mono text-[11px] text-slate-400">{H(CentralEuropeanTime.FormatCet(lastUpdated))}</span>""";

            sb.Append($"""
                <div class="surface-card overflow-hidden {(isMe ? "ring-1 ring-sky-500" : "")}">
                  <div class="px-4 py-3 bg-slate-50 border-b border-slate-200 flex items-center justify-between gap-2">
                    <div class="flex items-center gap-2 min-w-0">
                      <span class="font-bold text-sm text-slate-900 truncate">{H(item.User.DisplayName)}</span>
                      <span class="font-mono text-xs text-slate-400">@{H(item.User.Username)}</span>
                      {(isMe ? """<span class="px-1.5 py-0.5 text-[10px] font-bold uppercase rounded bg-sky-100 text-sky-800">Ty</span>""" : "")}
                    </div>
                    {headerRight}
                  </div>
                  <div class="divide-y divide-slate-100">
                """);

            if (item.Score is not null)
            {
                foreach (var d in item.Score.Details)
                {
                    var ptsBadge = d.TotalPoints > 0
                        ? (d.ExactPositionBonus > 0 || (ev.EventType == EventType.Qualification && d.ActualRank == 1)
                            ? $"""<span class="font-mono text-xs font-bold px-2 py-0.5 rounded bg-emerald-100 text-emerald-900">+{d.TotalPoints} (dokładnie #{d.ActualRank})</span>"""
                            : $"""<span class="font-mono text-xs font-semibold px-2 py-0.5 rounded bg-sky-100 text-sky-900">+{d.TotalPoints} (FIS #{d.ActualRank})</span>""")
                        : d.InRange
                            ? $"""<span class="font-mono text-xs font-semibold px-2 py-0.5 rounded bg-sky-50 text-sky-800">0 · w przedziale (FIS #{d.ActualRank})</span>"""
                            : $"""<span class="font-mono text-xs text-slate-400">0 {(d.ActualRank.HasValue ? $"(FIS #{d.ActualRank})" : "")}</span>""";

                    sb.Append($"""
                        <div class="px-4 py-2 flex items-center justify-between gap-2 text-xs">
                          <div class="flex items-center gap-2 min-w-0">
                            <span class="font-mono font-bold text-slate-500 w-5">{d.PredictedPosition}.</span>
                            <span class="nation-tag">{H(d.Nation)}</span>
                            <span class="font-medium text-slate-800 truncate">{H(d.AthleteName)}</span>
                          </div>
                          <div class="shrink-0">{ptsBadge}</div>
                        </div>
                        """);
                }

                foreach (var rb in item.Score.RangeBonuses)
                {
                    var rbBadge = rb.Achieved
                        ? $"""<span class="font-mono text-xs font-bold px-2 py-0.5 rounded bg-amber-100 text-amber-900">+{rb.Points} bonus za komplet</span>"""
                        : $"""<span class="font-mono text-xs text-slate-400">0 · {rb.InRangeCount}/{rb.SlotCount} w przedziale</span>""";
                    sb.Append($"""
                        <div class="px-4 py-2 flex items-center justify-between gap-2 text-xs bg-slate-50/60">
                          <span class="font-semibold text-slate-600">{H(rb.Label)} set</span>
                          <div class="shrink-0">{rbBadge}</div>
                        </div>
                        """);
                }
            }
            else
            {
                foreach (var p in item.Picks)
                {
                    sb.Append($"""
                        <div class="px-4 py-2 flex items-center justify-between gap-2 text-xs">
                          <div class="flex items-center gap-2 min-w-0">
                            <span class="font-mono font-bold text-slate-500 w-5">{p.Position}.</span>
                            <span class="nation-tag">{H(p.Nation)}</span>
                            <span class="font-medium text-slate-800 truncate">{H(p.AthleteName)}</span>
                          </div>
                        </div>
                        """);
                }
            }

            sb.Append("""
                  </div>
                </div>
                """);
        }

        sb.Append("""
              </div>
            </section>
            """);
        return sb.ToString();
    }
}
