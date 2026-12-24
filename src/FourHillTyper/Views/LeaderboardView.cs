using System.Text;
using FourHillTyper.Models;
using static FourHillTyper.Views.HtmlHelpers;

namespace FourHillTyper.Views;

public static class LeaderboardView
{
    public static string Render(
        IReadOnlyList<LeaderboardEntry> entries,
        UserRecord? currentUser,
        IReadOnlyList<TournamentEvent> events)
    {
        var officialEvents = events.Count(e => e.Status == EventStatus.Official);
        var hasProvisionalOverall = entries.Any(e => e.ProvisionalOverallPoints > 0) ||
                                    events.Any(e => e.EventType == EventType.Overall && e.Status == EventStatus.Provisional);

        var sb = new StringBuilder();
        sb.Append($"""
            <div class="mb-6 flex flex-col sm:flex-row sm:items-end justify-between gap-3">
              <div>
                <div class="text-xs font-semibold uppercase tracking-wider text-sky-700 mb-1">
                  75th Vierschanzentournee · General Classification
                </div>
                <h1 class="text-2xl font-extrabold tracking-tight text-slate-900">League Standings</h1>
                <p class="text-sm text-slate-600 mt-1">
                  Updated automatically after each official FIS qualification and competition result ({officialEvents} / {events.Count} events official).
                </p>
              </div>
              <div class="font-mono text-xs text-slate-500">
                Max possible tournament total: <span class="font-bold text-slate-800">922 pts</span>
              </div>
            </div>
            """);

        if (entries.Count == 0)
        {
            sb.Append("""
                <div class="surface-card p-10 text-center">
                  <h2 class="text-base font-bold text-slate-900">No players registered yet</h2>
                  <p class="text-sm text-slate-600 mt-1 mb-5">Create the first account and submit your Overall Tournament Top 10 before Oberstdorf Qualification starts.</p>
                  <a href="/auth" hx-get="/auth" hx-target="#main-view" hx-push-url="true" class="btn-primary text-sm px-4 py-2">
                    Create Account →
                  </a>
                </div>
                """);
            return sb.ToString();
        }

        sb.Append("""
            <div class="surface-card overflow-hidden">
              <div class="overflow-x-auto">
                <table class="w-full text-left border-collapse">
                  <thead>
                    <tr class="bg-slate-50 border-b border-slate-200 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                      <th class="py-3.5 pl-5 pr-3 w-16">Rank</th>
                      <th class="py-3.5 px-3">Player</th>
                      <th class="py-3.5 px-3 text-right">Quali</th>
                      <th class="py-3.5 px-3 text-right">4 Hills</th>
                      <th class="py-3.5 px-3 text-right">Overall (10×)</th>
            """);

        if (hasProvisionalOverall)
        {
            sb.Append("""<th class="py-3.5 px-3 text-right text-amber-700">Live 4HT</th>""");
        }

        sb.Append("""
                      <th class="py-3.5 px-3 text-right">Exact Hits</th>
                      <th class="py-3.5 px-3 text-right">Picks</th>
                      <th class="py-3.5 pl-3 pr-5 text-right">Official Pts</th>
                    </tr>
                  </thead>
                  <tbody class="divide-y divide-slate-100 text-sm">
            """);

        foreach (var entry in entries)
        {
            var isMe = currentUser is not null && currentUser.Id == entry.UserId;
            var rowBg = isMe ? "bg-sky-50/60" : "hover:bg-slate-50/70";
            var rankBadge = entry.Rank switch
            {
                1 => """<span class="slot-badge slot-badge-gold">1</span>""",
                2 => """<span class="slot-badge slot-badge-silver">2</span>""",
                3 => """<span class="slot-badge slot-badge-bronze">3</span>""",
                _ => $"""<span class="font-mono font-semibold text-slate-500 pl-2">{entry.Rank}</span>"""
            };

            sb.Append($"""
                <tr class="{rowBg} transition-colors">
                  <td class="py-3.5 pl-5 pr-3">{rankBadge}</td>
                  <td class="py-3.5 px-3">
                    <div class="font-bold text-slate-900 flex items-center gap-2">
                      <span>{H(entry.DisplayName)}</span>
                      {(isMe ? """<span class="px-1.5 py-0.5 text-[10px] font-bold uppercase rounded bg-sky-100 text-sky-800">You</span>""" : "")}
                    </div>
                    <div class="font-mono text-xs text-slate-400">@{H(entry.Username)}</div>
                  </td>
                  <td class="py-3.5 px-3 text-right font-mono text-slate-600">{entry.QualiPoints}</td>
                  <td class="py-3.5 px-3 text-right font-mono text-slate-600">{entry.CompetitionPoints}</td>
                  <td class="py-3.5 px-3 text-right font-mono text-slate-600">{entry.OverallPoints}</td>
                """);

            if (hasProvisionalOverall)
            {
                sb.Append($"""
                    <td class="py-3.5 px-3 text-right font-mono text-amber-700 font-semibold" title="Projected total including current provisional 4HT standings">
                      {entry.OfficialPoints + entry.ProvisionalOverallPoints} <span class="text-xs font-normal">(+{entry.ProvisionalOverallPoints})</span>
                    </td>
                    """);
            }

            sb.Append($"""
                  <td class="py-3.5 px-3 text-right font-mono text-slate-600">{entry.ExactHits}</td>
                  <td class="py-3.5 px-3 text-right font-mono text-xs text-slate-500">{entry.SubmittedEventsCount}/{events.Count}</td>
                  <td class="py-3.5 pl-3 pr-5 text-right font-mono font-extrabold text-base text-slate-900">{entry.OfficialPoints}</td>
                </tr>
                """);
        }

        sb.Append("""
                  </tbody>
                </table>
              </div>
            </div>
            """);

        return sb.ToString();
    }
}
