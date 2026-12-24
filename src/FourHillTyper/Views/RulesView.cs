namespace FourHillTyper.Views;

public static class RulesView
{
    public static string Render() => """
        <div class="max-w-4xl mx-auto space-y-6">
          <div>
            <div class="text-xs font-semibold uppercase tracking-wider text-sky-700 mb-1">
              League Handbook · 75th Vierschanzentournee
            </div>
            <h1 class="text-2xl font-extrabold tracking-tight text-slate-900">Scoring Rules &amp; Deadlines</h1>
            <p class="text-sm text-slate-600 mt-1">
              All schedules, startlists, and official race classifications are synchronized directly from <span class="font-mono text-slate-800">fis-ski.com</span>.
            </p>
          </div>

          <section class="surface-card overflow-hidden">
            <div class="px-5 py-4 bg-slate-50 border-b border-slate-200 flex items-center justify-between">
              <h2 class="font-bold text-slate-900 text-base">1. Single Competition Top 10 (4 Hills)</h2>
              <span class="font-mono text-xs font-bold text-slate-700">Max 63 pts / hill</span>
            </div>
            <div class="p-5 space-y-4 text-sm text-slate-700">
              <p>
                Before each individual competition (Oberstdorf, Garmisch-Partenkirchen, Innsbruck, Bischofshofen), order your predicted <strong>Top 10</strong> ski jumpers. You score <strong>exact-position points</strong> for every jumper on the right place, plus a single <strong>range set bonus</strong> when <em>all</em> jumpers you put in a range (<span class="font-mono">1–3</span>, <span class="font-mono">4–6</span>, <span class="font-mono">7–10</span>) finish inside that range, in any order:
              </p>
              <div class="overflow-x-auto border border-slate-200 rounded-lg">
                <table class="w-full text-left border-collapse text-sm">
                  <thead>
                    <tr class="bg-slate-50 border-b border-slate-200 text-xs font-bold uppercase text-slate-500">
                      <th class="py-2.5 px-4">Range</th>
                      <th class="py-2.5 px-4">Exact Position</th>
                      <th class="py-2.5 px-4">Set Bonus (all guessed)</th>
                      <th class="py-2.5 px-4 text-right">Max per Range</th>
                    </tr>
                  </thead>
                  <tbody class="divide-y divide-slate-100">
                    <tr>
                      <td class="py-3 px-4 font-bold text-slate-900">Podium 1–3</td>
                      <td class="py-3 px-4 font-mono font-semibold text-emerald-700">1st +10 · 2nd +8 · 3rd +7</td>
                      <td class="py-3 px-4 font-mono">+6 pts (all 3)</td>
                      <td class="py-3 px-4 text-right font-mono font-bold">31 pts</td>
                    </tr>
                    <tr>
                      <td class="py-3 px-4 font-bold text-slate-900">Places 4–6</td>
                      <td class="py-3 px-4 font-mono font-semibold text-emerald-700">+5 pts each</td>
                      <td class="py-3 px-4 font-mono">+4 pts (all 3)</td>
                      <td class="py-3 px-4 text-right font-mono font-bold">19 pts</td>
                    </tr>
                    <tr>
                      <td class="py-3 px-4 font-bold text-slate-900">Places 7–10</td>
                      <td class="py-3 px-4 font-mono font-semibold text-emerald-700">+3 pts each</td>
                      <td class="py-3 px-4 font-mono">+1 pt (all 4)</td>
                      <td class="py-3 px-4 text-right font-mono font-bold">13 pts</td>
                    </tr>
                  </tbody>
                </table>
              </div>
              <p class="text-xs text-slate-500">
                Example: you predict A–B–C for the podium and the result is C–A–B → no exact points, but the full podium set earns <span class="font-mono font-semibold">+6 pts</span>. If only 2 of your 3 podium picks reach the podium, the set bonus is <span class="font-mono font-semibold">0</span>. Ex-aequo (tied) positions are scored strictly by each athlete's official FIS rank.
              </p>
            </div>
          </section>

          <section class="surface-card overflow-hidden">
            <div class="px-5 py-4 bg-slate-50 border-b border-slate-200 flex items-center justify-between">
              <h2 class="font-bold text-slate-900 text-base">2. Overall Tournament Top 10 (10× Multiplier)</h2>
              <span class="font-mono text-xs font-bold text-amber-800">Max 630 pts</span>
            </div>
            <div class="p-5 text-sm text-slate-700 space-y-2">
              <p>
                Before the <strong>1st Qualification in Oberstdorf</strong> starts, predict the final Top 10 of the entire Four Hills Tournament general classification.
              </p>
              <p>
                Points follow the Single Competition table multiplied by <strong>10×</strong> (e.g. exact tournament winner = <span class="font-mono font-semibold">100 pts</span>; full podium set in any order = <span class="font-mono font-semibold">60 pts</span>; exact 4th–6th = <span class="font-mono font-semibold">50 pts</span> each; exact 7th–10th = <span class="font-mono font-semibold">30 pts</span> each).
              </p>
            </div>
          </section>

          <section class="surface-card overflow-hidden">
            <div class="px-5 py-4 bg-slate-50 border-b border-slate-200 flex items-center justify-between">
              <h2 class="font-bold text-slate-900 text-base">3. Qualifications (4 Hills)</h2>
              <span class="font-mono text-xs font-bold text-slate-700">Max 10 pts / quali</span>
            </div>
            <div class="p-5 text-sm text-slate-700 space-y-2">
              <p>
                Before each qualification round, pick <strong>1 ski jumper</strong> to win qualification:
              </p>
              <div class="grid grid-cols-5 sm:grid-cols-10 gap-1.5 pt-1 text-center font-mono text-xs">
                <div class="p-2 rounded bg-amber-50 border border-amber-200"><div class="text-slate-500">1st</div><div class="font-bold text-slate-900">10p</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">2nd</div><div class="font-bold text-slate-900">9p</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">3rd</div><div class="font-bold text-slate-900">8p</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">4th</div><div class="font-bold text-slate-900">7p</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">5th</div><div class="font-bold text-slate-900">6p</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">6th</div><div class="font-bold text-slate-900">5p</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">7th</div><div class="font-bold text-slate-900">4p</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">8th</div><div class="font-bold text-slate-900">3p</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">9th</div><div class="font-bold text-slate-900">2p</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">10th</div><div class="font-bold text-slate-900">1p</div></div>
              </div>
              <p class="text-xs text-slate-500 pt-1">
                Finishing 11th or lower awards <span class="font-mono font-semibold">0 pts</span>.
              </p>
            </div>
          </section>
        </div>
        """;
}
