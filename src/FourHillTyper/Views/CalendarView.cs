using System.Text;
using FourHillTyper.Models;
using FourHillTyper.Services;
using static FourHillTyper.Views.HtmlHelpers;

namespace FourHillTyper.Views;

public static class CalendarView
{
    public static string Render(
        UserRecord? currentUser,
        IReadOnlyList<TournamentEvent> events,
        IReadOnlyDictionary<string, List<PredictionEntry>> currentUserPicksByEvent,
        IReadOnlyDictionary<string, int> leaguePickCountsByEvent,
        IReadOnlyDictionary<string, List<EventResultRow>> resultsByEvent,
        DateTimeOffset nowUtc)
    {
        var nextUpcoming = events
            .Where(e => !e.IsLocked(nowUtc))
            .OrderBy(e => e.StartsAtUtc)
            .ThenBy(e => e.SortOrder)
            .FirstOrDefault();

        var activeEventsCount = events.Count(e => e.Status != EventStatus.Cancelled);
        var submittedCount = currentUserPicksByEvent.Count(kv =>
            kv.Value.Count > 0 && events.Any(e => e.Id == kv.Key && e.Status != EventStatus.Cancelled));
        var officialCount = events.Count(e => e.Status == EventStatus.Official);

        var nextBanner = nextUpcoming is not null
            ? $"""
              <div class="surface-card p-5 sm:p-6 mb-6 flex flex-col md:flex-row md:items-center justify-between gap-4">
                <div>
                  <div class="text-xs font-semibold uppercase tracking-wider text-sky-700 mb-1">
                    Następny termin typowania · {H(CentralEuropeanTime.FormatRelative(nextUpcoming.StartsAtUtc, nowUtc))}
                  </div>
                  <h1 class="text-xl sm:text-2xl font-extrabold tracking-tight text-slate-900">
                    Kalendarz 75. Turnieju Czterech Skoczni
                  </h1>
                  <p class="text-sm text-slate-600 mt-1">
                    <span class="font-semibold text-slate-800">{H(nextUpcoming.Title)}</span> zamyka się
                    <span class="font-mono font-medium text-slate-800">{H(CentralEuropeanTime.FormatCet(nextUpcoming.StartsAtUtc))}</span>.
                    {(nextUpcoming.Id is "overall" or "oberstdorf-quali" ? " Pamiętaj: typowanie klasyfikacji Turnieju zamyka się przed kwalifikacjami w Oberstdorfie!" : "")}
                  </p>
                </div>
                <div class="flex flex-wrap items-center gap-3 shrink-0">
                  <div class="px-3.5 py-2 rounded-lg bg-slate-50 border border-slate-200 text-right">
                    <div class="text-[11px] uppercase tracking-wider text-slate-500 font-semibold">
                      {(currentUser is not null ? "Twoje typy" : "Ukończone")}
                    </div>
                    <div class="font-mono font-bold text-base text-slate-900">
                      {(currentUser is not null ? $"{submittedCount} / {activeEventsCount}" : $"{officialCount} / {activeEventsCount} oficjalnych")}
                    </div>
                  </div>
                  <a id="btn-next-deadline"
                     href="/events/{H(nextUpcoming.Id)}"
                     hx-get="/events/{H(nextUpcoming.Id)}"
                     hx-target="#main-view"
                     hx-push-url="true"
                     class="btn-primary px-4 py-2.5 text-sm">
                    Otwórz {H(nextUpcoming.EventType == EventType.Overall ? "klasyfikację Turnieju" : nextUpcoming.Venue)} →
                  </a>
                </div>
              </div>
              """
            : """
              <div class="surface-card p-5 sm:p-6 mb-6">
                <h1 class="text-xl sm:text-2xl font-extrabold tracking-tight text-slate-900">
                  Kalendarz 75. Turnieju Czterech Skoczni
                </h1>
                <p class="text-sm text-slate-600 mt-1">
                  Wszystkie terminy typowania zostały zamknięte. Sprawdź poniżej końcową klasyfikację FIS i wyniki graczy.
                </p>
              </div>
              """;

        var sb = new StringBuilder();
        sb.Append(nextBanner);

        // 1. Pre-Tournament Overall Top 10 Card
        var overallEvent = events.FirstOrDefault(e => e.EventType == EventType.Overall);
        if (overallEvent is not null)
        {
            sb.Append("""
                <section aria-labelledby="heading-overall" class="mb-8">
                  <div class="flex items-baseline justify-between mb-3">
                    <h2 id="heading-overall" class="text-xs font-bold uppercase tracking-wider text-slate-500">
                      Klasyfikacja przedturniejowa · mnożnik punktów 10×
                    </h2>
                    <span class="font-mono text-xs text-amber-800 font-semibold">Maks. 630 pkt</span>
                  </div>
                """);
            sb.Append(RenderEventCard(
                overallEvent,
                currentUser,
                currentUserPicksByEvent.TryGetValue(overallEvent.Id, out var op) ? op : [],
                leaguePickCountsByEvent.GetValueOrDefault(overallEvent.Id, 0),
                resultsByEvent.TryGetValue(overallEvent.Id, out var or) ? or : [],
                nowUtc,
                isFeaturedOverall: true));
            sb.Append("</section>");
        }

        // 2. Four Hills grouped by HillOrder 1..4
        var hillGroups = events
            .Where(e => e.HillOrder > 0)
            .GroupBy(e => e.HillOrder)
            .OrderBy(g => g.Key);

        sb.Append("""
            <section aria-labelledby="heading-hills">
              <div class="flex items-baseline justify-between mb-4">
                <h2 id="heading-hills" class="text-xs font-bold uppercase tracking-wider text-slate-500">
                  Zawody Turnieju · Kwalifikacje i konkursy indywidualne
                </h2>
                <span class="font-mono text-xs text-slate-500">Kwalifikacje: 10→1 pkt · Konkurs: maks. 63 pkt</span>
              </div>
              <div class="space-y-6">
            """);

        foreach (var group in hillGroups)
        {
            var hillEvents = group
                .OrderBy(e => e.StartsAtUtc)
                .ThenBy(e => e.EventType)
                .ThenBy(e => e.SortOrder)
                .ToList();
            var first = hillEvents[0];
            var gridCols = hillEvents.Count == 3 ? "md:grid-cols-3" : "md:grid-cols-2";
            sb.Append($"""
                <div class="surface-card overflow-hidden">
                  <div class="px-5 py-3.5 bg-slate-50/90 border-b border-slate-200/80 flex flex-wrap items-center justify-between gap-2">
                    <div class="flex items-center gap-2.5">
                      <span class="inline-flex items-center justify-center w-6 h-6 rounded-md bg-slate-900 text-white font-mono text-xs font-bold">
                        {group.Key}
                      </span>
                      <span class="text-base">{NationFlag(first.Country)}</span>
                      <h3 class="font-bold text-slate-900 text-base">{H(first.Venue)}</h3>
                      <span class="text-xs text-slate-500 font-medium">· {H(first.HillName)}</span>
                    </div>
                    <a href="{H(first.FisEventUrl)}"
                       target="_blank"
                       rel="noopener"
                       class="font-mono text-xs text-slate-500 hover:text-sky-700">
                      Zawody FIS #{first.FisEventId} ↗
                    </a>
                  </div>
                  <div class="grid grid-cols-1 {gridCols} gap-px bg-slate-200/80">
                """);

            foreach (var ev in hillEvents)
            {
                sb.Append(RenderEventCard(
                    ev,
                    currentUser,
                    currentUserPicksByEvent.TryGetValue(ev.Id, out var up) ? up : [],
                    leaguePickCountsByEvent.GetValueOrDefault(ev.Id, 0),
                    resultsByEvent.TryGetValue(ev.Id, out var res) ? res : [],
                    nowUtc,
                    isFeaturedOverall: false));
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

    private static string RenderEventCard(
        TournamentEvent ev,
        UserRecord? currentUser,
        IReadOnlyList<PredictionEntry> userPicks,
        int leagueSubmissionsCount,
        IReadOnlyList<EventResultRow> results,
        DateTimeOffset nowUtc,
        bool isFeaturedOverall)
    {
        var locked = ev.IsLocked(nowUtc);
        var statusBadge = ev.Status switch
        {
            EventStatus.Official => """<span class="badge badge-official">Oficjalne wyniki FIS</span>""",
            EventStatus.Provisional => """<span class="badge badge-provisional">Tymczasowa klasyfikacja 4HT</span>""",
            EventStatus.Cancelled => """<span class="badge badge-locked">Odwołano</span>""",
            _ when locked => """<span class="badge badge-locked">Zamknięte · Oczekiwanie na FIS</span>""",
            _ => $"""<span class="badge badge-open">Otwarte · {H(CentralEuropeanTime.FormatRelative(ev.StartsAtUtc, nowUtc))}</span>"""
        };

        var typeLabel = ev.EventType switch
        {
            EventType.Overall => "Klasyfikacja Turnieju (10×)",
            EventType.Qualification => "Zwycięzca kwalifikacji",
            _ => "Dziesiątka konkursu"
        };

        string pickSummaryHtml;
        if (userPicks.Count > 0)
        {
            var preview = string.Join(" · ", userPicks.Take(3).Select(p => $"{p.Position}. {H(ShortSurname(p.AthleteName))}"));
            if (userPicks.Count > 3)
            {
                preview += $" (+{userPicks.Count - 3})";
            }

            pickSummaryHtml = $"""
                <div class="mt-3 px-3 py-2 rounded-md bg-emerald-50/70 border border-emerald-200/80 text-xs flex items-center justify-between gap-2">
                  <div class="truncate text-emerald-950">
                    <span class="font-bold text-emerald-800">✓ Twój typ:</span> {preview}
                  </div>
                  <span class="font-mono text-[11px] text-emerald-700 shrink-0">{userPicks.Count}/{ev.MaxPicks}</span>
                </div>
                """;
        }
        else if (currentUser is not null && !locked)
        {
            pickSummaryHtml = $"""
                <div class="mt-3 px-3 py-2 rounded-md bg-amber-50/70 border border-amber-200/80 text-xs text-amber-900 flex items-center justify-between">
                  <span>Nie przesłano jeszcze typu</span>
                  <span class="font-mono font-semibold">0/{ev.MaxPicks}</span>
                </div>
                """;
        }
        else
        {
            pickSummaryHtml = "";
        }

        string resultsPreviewHtml = "";
        if (results.Count > 0)
        {
            var top3 = string.Join(" · ", results.Take(3).Select(r => $"{r.Rank}. {H(ShortSurname(r.AthleteName))} ({H(r.Nation)})"));
            resultsPreviewHtml = $"""
                <div class="mt-2.5 px-3 py-2 rounded-md bg-slate-100/80 text-xs text-slate-700 truncate">
                  <span class="font-semibold text-slate-900">Top 3 FIS:</span> {top3}
                </div>
                """;
        }

        var actionLabel = !locked && currentUser is not null
            ? (userPicks.Count > 0 ? "Edytuj typ" : "Utwórz typ")
            : (results.Count > 0 ? "Wyniki i punkty" : "Typy ligi");

        var containerClass = isFeaturedOverall
            ? "surface-card p-5 sm:p-6 bg-amber-50/20"
            : "bg-white p-5 flex flex-col justify-between";

        return $"""
            <article id="event-card-{H(ev.Id)}" class="{containerClass}">
              <div>
                <div class="flex items-center justify-between gap-2 mb-2">
                  <span class="font-mono text-xs font-semibold text-slate-500 uppercase">{H(typeLabel)}</span>
                  {statusBadge}
                </div>
                <h4 class="font-bold text-slate-900 text-base">{H(ev.Title)}</h4>
                <div class="font-mono text-xs text-slate-500 mt-1">
                  Termin: {H(CentralEuropeanTime.FormatCet(ev.StartsAtUtc))}
                </div>
                {pickSummaryHtml}
                {resultsPreviewHtml}
              </div>

              <div class="mt-4 pt-3 border-t border-slate-100 flex items-center justify-between gap-3">
                <span class="text-xs text-slate-500">
                  <span class="font-mono font-semibold text-slate-700">{leagueSubmissionsCount}</span> {(leagueSubmissionsCount == 1 ? "typ ligi" : "typów ligi")}
                </span>
                <a id="btn-open-{H(ev.Id)}"
                   href="/events/{H(ev.Id)}"
                   hx-get="/events/{H(ev.Id)}"
                   hx-target="#main-view"
                   hx-push-url="true"
                   class="{(!locked && currentUser is not null && userPicks.Count == 0 ? "btn-primary" : "btn-secondary")} text-xs px-3.5 py-1.5">
                  {H(actionLabel)} →
                </a>
              </div>
            </article>
            """;
    }

    public static string ShortSurname(string fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return "";
        }

        // FIS formats names as "PREVC Domen" or "KOBAYASHI Ryoyu" — extract uppercase family name tokens
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var upperParts = parts.TakeWhile(p => p.Length > 1 && p.All(c => !char.IsLower(c))).ToList();
        if (upperParts.Count > 0 && upperParts.Count < parts.Length)
        {
            var surname = string.Join(" ", upperParts);
            var givenInitial = parts[upperParts.Count][0];
            return $"{FormatTitleCase(surname)} {givenInitial}.";
        }

        return fullName;
    }

    private static string FormatTitleCase(string upper)
    {
        var words = upper.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 1)
        {
            return char.ToUpperInvariant(upper[0]) + upper[1..].ToLowerInvariant();
        }

        return string.Join("-", upper.Split('-').Select(seg =>
            string.Join(" ", seg.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(w => char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()))));
    }
}
