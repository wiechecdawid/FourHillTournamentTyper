using FourHillTyper.Models;
using FourHillTyper.Services;
using static FourHillTyper.Views.HtmlHelpers;

namespace FourHillTyper.Views;

public static class LayoutView
{
    public static string RenderPage(
        string pageTitle,
        string activeTab,
        UserRecord? currentUser,
        SyncStatusRecord? latestSync,
        string mainHtml,
        bool isHtmxRequest,
        string? toastMessage = null,
        bool toastIsError = false)
    {
        if (isHtmxRequest)
        {
            var navOob = RenderTopBar(activeTab, currentUser, latestSync, includeOob: true);
            var toastOob = BuildToastContainer(currentUser, activeTab, toastMessage, toastIsError, includeOob: true);
            return $"{mainHtml}\n{navOob}\n{toastOob}";
        }

        var fullTitle = $"{H(pageTitle)} — 4HT Typer 2026/27";
        var toastInitial = BuildToastContainer(currentUser, activeTab, toastMessage, toastIsError, includeOob: false);

        return $$"""
            <!DOCTYPE html>
            <html lang="pl" class="h-full antialiased">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <title>{{fullTitle}}</title>
              <meta name="description" content="75. Turniej Czterech Skoczni FIS (2026/2027) — ligowe typowanie skoków narciarskich. Typuj kwalifikacje, dziesiątki zawodów i klasyfikację Turnieju z oficjalnymi wynikami FIS." />
              <link rel="preconnect" href="https://fonts.googleapis.com" />
              <link rel="preconnect" href="https://fonts.gstatic.com" crossorigin />
              <link href="https://fonts.googleapis.com/css2?family=JetBrains+Mono:wght@500;600;700&family=Plus+Jakarta+Sans:wght@400;500;600;700;800&display=swap" rel="stylesheet" />
              <link rel="icon" type="image/svg+xml" href="/favicon.svg" />
              <link rel="stylesheet" href="/css/app.css" />
              <script src="/js/htmx.min.js" defer></script>
              <script src="/js/picker.js" defer></script>
            </head>
            <body class="min-h-full flex flex-col bg-snow text-slate-900 selection:bg-sky-100 selection:text-sky-900">
              {{RenderTopBar(activeTab, currentUser, latestSync, includeOob: false)}}

              <main id="main-view" class="flex-1 w-full max-w-6xl mx-auto px-4 sm:px-6 lg:px-8 py-6 sm:py-8">
                {{mainHtml}}
              </main>

              {{toastInitial}}

              <footer class="border-t border-slate-200/80 bg-white/80 mt-12">
                <div class="max-w-6xl mx-auto px-4 sm:px-6 lg:px-8 pt-5 pb-24 sm:py-5 flex flex-col sm:flex-row items-center justify-between gap-3 text-xs text-slate-500">
                  <div class="flex items-center gap-2">
                    <span class="font-semibold text-slate-700">Liga 4HT Typowanie</span>
                    <span>·</span>
                    <span>75th Vierschanzentournee (2026/2027)</span>
                  </div>
                  <div class="flex items-center gap-3">
                    <span>Kalendarz i oficjalne wyniki synchronizowane z <a href="https://www.fis-ski.com/DB/ski-jumping/calendar-results.html?seasoncode=2027&amp;sectorcode=JP&amp;categorycode=WC&amp;gendercode=M" target="_blank" rel="noopener" class="font-medium text-sky-700 hover:underline">fis-ski.com</a></span>
                  </div>
                </div>
              </footer>
            </body>
            </html>
            """;
    }

    public static string RenderTopBar(
        string activeTab,
        UserRecord? currentUser,
        SyncStatusRecord? latestSync,
        bool includeOob)
    {
        var oobAttr = includeOob ? """ hx-swap-oob="true" """ : "";
        var calActive = activeTab == "calendar" ? "nav-link-active" : "nav-link";
        var lbActive = activeTab == "leaderboard" ? "nav-link-active" : "nav-link";
        var rulesActive = activeTab == "rules" ? "nav-link-active" : "nav-link";

        var syncHint = latestSync is null
            ? "Synchronizacja FIS oczekuje"
            : $"FIS: {CentralEuropeanTime.FormatCet(latestSync.SyncedAtUtc)}";

        var authSection = currentUser is not null
            ? $"""
              <div class="flex items-center gap-2.5">
                <span class="hidden sm:inline-flex items-center gap-1.5 px-2.5 py-1 rounded-md bg-slate-100 text-xs font-semibold text-slate-700">
                  <span class="w-1.5 h-1.5 rounded-full bg-emerald-600"></span>
                  {H(currentUser.DisplayName)}
                </span>
                <form method="post" action="/auth/logout" class="inline">
                  <button id="btn-logout" type="submit" class="text-xs font-semibold text-slate-500 hover:text-slate-900 px-2.5 py-1.5 rounded-md hover:bg-slate-100 transition-colors">
                    Wyloguj
                  </button>
                </form>
              </div>
              """
            : """
              <a id="nav-auth"
                 href="/auth"
                 hx-get="/auth"
                 hx-target="#main-view"
                 hx-swap="innerHTML show:window:top"
                 hx-push-url="true"
                 class="btn-primary text-xs px-3.5 py-1.5">
                Zaloguj się / Dołącz
              </a>
              """;

        return $"""
            <header id="top-nav"{oobAttr} class="sticky top-0 z-40 bg-white/95 backdrop-blur border-b border-slate-200/90 shadow-xs">
              <div class="max-w-6xl mx-auto px-4 sm:px-6 lg:px-8">
                <div class="flex items-center justify-between h-16 gap-3">
                  <div class="flex items-center gap-6">
                    <a id="nav-brand"
                       href="/"
                       hx-get="/"
                       hx-target="#main-view"
                       hx-push-url="true"
                       class="flex items-center gap-2.5 group">
                      <div class="w-9 h-9 rounded-lg bg-slate-900 text-white flex items-center justify-center font-mono font-bold text-sm tracking-tight shadow-xs group-hover:bg-sky-700 transition-colors">
                        4HT
                      </div>
                      <div class="leading-tight">
                        <div class="font-extrabold text-sm tracking-tight text-slate-900">4HT Typowanie</div>
                        <div class="font-mono text-[11px] text-slate-500">2026 / 2027 · PŚ mężczyzn</div>
                      </div>
                    </a>

                    <nav aria-label="Nawigacja główna" class="hidden md:flex items-center gap-1">
                      <a id="nav-calendar" href="/" hx-get="/" hx-target="#main-view" hx-push-url="true" class="{calActive}">Kalendarz i typy</a>
                      <a id="nav-leaderboard" href="/leaderboard" hx-get="/leaderboard" hx-target="#main-view" hx-push-url="true" class="{lbActive}">Klasyfikacja</a>
                      <a id="nav-rules" href="/rules" hx-get="/rules" hx-target="#main-view" hx-push-url="true" class="{rulesActive}">Zasady punktacji</a>
                    </nav>
                  </div>

                  <div class="flex items-center gap-2.5">
                    <div id="fis-sync-widget" class="flex items-center gap-2">
                      <span class="hidden lg:inline font-mono text-[11px] text-slate-500" title="{H(latestSync?.Message ?? "Synchronizacja oficjalnych danych FIS")}">
                        {H(syncHint)}
                      </span>
                      <button id="btn-fis-sync"
                              type="button"
                              hx-post="/fis/sync"
                              hx-target="#toast-container"
                              hx-swap="outerHTML"
                              hx-indicator="#sync-spinner"
                              class="btn-secondary text-xs px-2.5 py-1.5 inline-flex items-center gap-1.5"
                              title="Pobierz aktualną listę skoczków PŚ, godziny startów i oficjalne wyniki z fis-ski.com">
                        <span id="sync-spinner" class="htmx-indicator inline-block w-3 h-3 border-2 border-slate-400 border-t-slate-800 rounded-full animate-spin"></span>
                        <span>Synchronizuj FIS</span>
                      </button>
                    </div>
                    {authSection}
                  </div>
                </div>

                <nav aria-label="Nawigacja mobilna" class="flex md:hidden items-center gap-1 pb-2.5 -mt-1 overflow-x-auto">
                  <a id="nav-calendar-mobile" href="/" hx-get="/" hx-target="#main-view" hx-push-url="true" class="{calActive} text-xs">Kalendarz i typy</a>
                  <a id="nav-leaderboard-mobile" href="/leaderboard" hx-get="/leaderboard" hx-target="#main-view" hx-push-url="true" class="{lbActive} text-xs">Klasyfikacja</a>
                  <a id="nav-rules-mobile" href="/rules" hx-get="/rules" hx-target="#main-view" hx-push-url="true" class="{rulesActive} text-xs">Zasady punktacji</a>
                </nav>
              </div>
            </header>
            """;
    }

    public static bool ShouldShowLoggedOutToast(UserRecord? currentUser, string activeTab) =>
        currentUser is null && !string.Equals(activeTab, "auth", StringComparison.OrdinalIgnoreCase);

    public static string RenderLoggedOutToastCard() =>
        """
        <div id="toast-logged-out" data-toast-card role="status" aria-live="polite" class="pointer-events-auto w-full rounded-xl bg-slate-900 text-white border-2 border-amber-400 shadow-2xl ring-4 ring-amber-400/25 px-4 py-3.5 flex items-center justify-between gap-3">
          <a id="toast-login-link"
             href="/auth"
             hx-get="/auth"
             hx-target="#main-view"
             hx-swap="innerHTML show:window:top"
             hx-push-url="true"
             class="flex-1 min-w-0 flex flex-wrap items-center justify-between gap-2.5 group">
            <div class="flex items-center gap-2.5 min-w-0">
              <span class="w-7 h-7 rounded-full bg-amber-400 text-slate-950 flex items-center justify-center font-extrabold text-sm shrink-0" aria-hidden="true">!</span>
              <span class="text-sm sm:text-[15px] font-bold tracking-tight text-white leading-snug">Jesteś wylogowany.</span>
            </div>
            <span class="bg-amber-400 group-hover:bg-amber-300 text-slate-950 font-extrabold text-xs sm:text-sm px-3.5 py-1.5 rounded-lg inline-flex items-center gap-1.5 shadow-xs transition-colors shrink-0">
              <span>Zaloguj się</span>
              <svg class="w-3.5 h-3.5" viewBox="0 0 20 20" fill="currentColor" aria-hidden="true">
                <path fill-rule="evenodd" d="M3 10a.75.75 0 0 1 .75-.75h10.638L10.23 5.29a.75.75 0 1 1 1.04-1.08l5.5 5.25a.75.75 0 0 1 0 1.08l-5.5 5.25a.75.75 0 1 1-1.04-1.08l4.158-3.96H3.75A.75.75 0 0 1 3 10Z" clip-rule="evenodd" />
              </svg>
            </span>
          </a>
          <button type="button"
                  aria-label="Zamknij powiadomienie"
                  onclick="this.closest('#toast-logged-out')?.remove()"
                  class="text-slate-400 hover:text-white p-1 -mr-1 rounded-md hover:bg-slate-800 transition-colors font-bold text-sm shrink-0">
            ✕
          </button>
        </div>
        """;

    private static string RenderNoticeToastCard(string message, bool isError)
    {
        var tone = isError
            ? "bg-red-950 text-red-50 border-red-800"
            : "bg-slate-900 text-white border-slate-700";

        return $"""
            <div data-toast-card role="status" aria-live="polite" class="pointer-events-auto w-full sm:w-auto sm:min-w-[16rem] px-4 py-3 rounded-lg border shadow-lg text-xs font-medium flex items-center justify-between gap-3 {tone}">
              <span>{H(message)}</span>
              <button type="button" aria-label="Zamknij powiadomienie" onclick="this.closest('[data-toast-card]')?.remove()" class="opacity-70 hover:opacity-100 font-bold shrink-0">✕</button>
            </div>
            """;
    }

    public static string RenderToastContainer(string innerHtml, bool includeOob)
    {
        var oob = includeOob ? """ hx-swap-oob="true" """ : "";
        return $"""
            <div id="toast-container"{oob} class="fixed bottom-4 inset-x-4 sm:inset-x-auto sm:bottom-5 sm:right-5 z-50 sm:w-full sm:max-w-md pointer-events-none flex flex-col gap-2.5 items-stretch sm:items-end">{innerHtml}</div>
            """;
    }

    public static string BuildToastContainer(
        UserRecord? currentUser,
        string activeTab,
        string? toastMessage,
        bool toastIsError,
        bool includeOob)
    {
        var inner = new System.Text.StringBuilder();
        if (!string.IsNullOrWhiteSpace(toastMessage))
        {
            inner.Append(RenderNoticeToastCard(toastMessage, toastIsError));
        }

        if (ShouldShowLoggedOutToast(currentUser, activeTab))
        {
            inner.Append(RenderLoggedOutToastCard());
        }

        return RenderToastContainer(inner.ToString(), includeOob);
    }

    public static string RenderToast(string message, bool isError, bool includeOob) =>
        RenderToastContainer(RenderNoticeToastCard(message, isError), includeOob);
}
