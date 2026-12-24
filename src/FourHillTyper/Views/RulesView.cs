namespace FourHillTyper.Views;

public static class RulesView
{
    public static string Render() => """
        <div class="max-w-4xl mx-auto space-y-6">
          <div>
            <div class="text-xs font-semibold uppercase tracking-wider text-sky-700 mb-1">
              Podręcznik ligi · 75. Turniej Czterech Skoczni
            </div>
            <h1 class="text-2xl font-extrabold tracking-tight text-slate-900">Zasady punktacji i terminy</h1>
            <p class="text-sm text-slate-600 mt-1">
              Wszystkie harmonogramy, listy startowe i oficjalne klasyfikacje są synchronizowane bezpośrednio z <span class="font-mono text-slate-800">fis-ski.com</span>.
            </p>
          </div>

          <section class="surface-card overflow-hidden">
            <div class="px-5 py-4 bg-slate-50 border-b border-slate-200 flex items-center justify-between">
              <h2 class="font-bold text-slate-900 text-base">1. Dziesiątka pojedynczego konkursu (4 skocznie)</h2>
              <span class="font-mono text-xs font-bold text-slate-700">Maks. 63 pkt / skocznia</span>
            </div>
            <div class="p-5 space-y-4 text-sm text-slate-700">
              <p>
                Przed każdym konkursem indywidualnym (Oberstdorf, Garmisch-Partenkirchen, Innsbruck, Bischofshofen) ustal przewidywaną <strong>dziesiątkę</strong> skoczków. Zdobywasz <strong>punkty za dokładne miejsce</strong> za trafny wybór, a także pojedynczy <strong>bonus za kompletny przedział</strong>, gdy <em>wszyscy</em> skoczkowie wytypowani w jednym przedziale (<span class="font-mono">1–3</span>, <span class="font-mono">4–6</span>, <span class="font-mono">7–10</span>) ukończą konkurs w tym przedziale, bez względu na kolejność:
              </p>
              <div class="overflow-x-auto border border-slate-200 rounded-lg">
                <table class="w-full text-left border-collapse text-sm">
                  <thead>
                    <tr class="bg-slate-50 border-b border-slate-200 text-xs font-bold uppercase text-slate-500">
                      <th class="py-2.5 px-4">Przedział</th>
                      <th class="py-2.5 px-4">Dokładne miejsce</th>
                      <th class="py-2.5 px-4">Bonus za komplet</th>
                      <th class="py-2.5 px-4 text-right">Maks. za przedział</th>
                    </tr>
                  </thead>
                  <tbody class="divide-y divide-slate-100">
                    <tr>
                      <td class="py-3 px-4 font-bold text-slate-900">Podium 1–3</td>
                      <td class="py-3 px-4 font-mono font-semibold text-emerald-700">1. +10 · 2. +8 · 3. +7</td>
                      <td class="py-3 px-4 font-mono">+6 pkt (wszyscy 3)</td>
                      <td class="py-3 px-4 text-right font-mono font-bold">31 pkt</td>
                    </tr>
                    <tr>
                      <td class="py-3 px-4 font-bold text-slate-900">Miejsca 4–6</td>
                      <td class="py-3 px-4 font-mono font-semibold text-emerald-700">po +5 pkt</td>
                      <td class="py-3 px-4 font-mono">+4 pkt (wszyscy 3)</td>
                      <td class="py-3 px-4 text-right font-mono font-bold">19 pkt</td>
                    </tr>
                    <tr>
                      <td class="py-3 px-4 font-bold text-slate-900">Miejsca 7–10</td>
                      <td class="py-3 px-4 font-mono font-semibold text-emerald-700">po +3 pkt</td>
                      <td class="py-3 px-4 font-mono">+1 pkt (wszyscy 4)</td>
                      <td class="py-3 px-4 text-right font-mono font-bold">13 pkt</td>
                    </tr>
                  </tbody>
                </table>
              </div>
              <p class="text-xs text-slate-500">
                Przykład: typujesz A–B–C na podium, a wynik to C–A–B → brak punktów za dokładne miejsca, ale pełny zestaw podium daje <span class="font-mono font-semibold">+6 pkt</span>. Jeśli na podium znajdzie się tylko 2 z 3 typowanych skoczków, bonus wynosi <span class="font-mono font-semibold">0</span>. Miejsca ex aequo (remis) są punktowane według oficjalnej kolejności FIS każdego zawodnika.
              </p>
            </div>
          </section>

          <section class="surface-card overflow-hidden">
            <div class="px-5 py-4 bg-slate-50 border-b border-slate-200 flex items-center justify-between">
              <h2 class="font-bold text-slate-900 text-base">2. Dziesiątka klasyfikacji Turnieju (mnożnik 10×)</h2>
              <span class="font-mono text-xs font-bold text-amber-800">Maks. 630 pkt</span>
            </div>
            <div class="p-5 text-sm text-slate-700 space-y-2">
              <p>
                Przed rozpoczęciem <strong>1. kwalifikacji w Oberstdorfie</strong> typuj końcową dziesiątkę klasyfikacji generalnej całego Turnieju Czterech Skoczni.
              </p>
              <p>
                Punkty są zgodne z tabelą pojedynczego konkursu pomnożoną przez <strong>10×</strong> (np. dokładny zwycięzca Turnieju = <span class="font-mono font-semibold">100 pkt</span>; pełne podium w dowolnej kolejności = <span class="font-mono font-semibold">60 pkt</span>; dokładne miejsca 4–6 = <span class="font-mono font-semibold">50 pkt</span> za miejsce; dokładne miejsca 7–10 = <span class="font-mono font-semibold">30 pkt</span> za miejsce).
              </p>
            </div>
          </section>

          <section class="surface-card overflow-hidden">
            <div class="px-5 py-4 bg-slate-50 border-b border-slate-200 flex items-center justify-between">
              <h2 class="font-bold text-slate-900 text-base">3. Kwalifikacje (4 skocznie)</h2>
              <span class="font-mono text-xs font-bold text-slate-700">Maks. 10 pkt / kwalifikacje</span>
            </div>
            <div class="p-5 text-sm text-slate-700 space-y-2">
              <p>
                Przed każdą rundą kwalifikacyjną wybierz <strong>1 skoczka</strong>, który wygra kwalifikacje:
              </p>
              <div class="grid grid-cols-5 sm:grid-cols-10 gap-1.5 pt-1 text-center font-mono text-xs">
                <div class="p-2 rounded bg-amber-50 border border-amber-200"><div class="text-slate-500">1.</div><div class="font-bold text-slate-900">10 pkt</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">2.</div><div class="font-bold text-slate-900">9 pkt</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">3.</div><div class="font-bold text-slate-900">8 pkt</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">4.</div><div class="font-bold text-slate-900">7 pkt</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">5.</div><div class="font-bold text-slate-900">6 pkt</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">6.</div><div class="font-bold text-slate-900">5 pkt</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">7.</div><div class="font-bold text-slate-900">4 pkt</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">8.</div><div class="font-bold text-slate-900">3 pkt</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">9.</div><div class="font-bold text-slate-900">2 pkt</div></div>
                <div class="p-2 rounded bg-slate-50 border border-slate-200"><div class="text-slate-500">10.</div><div class="font-bold text-slate-900">1 pkt</div></div>
              </div>
              <p class="text-xs text-slate-500 pt-1">
                Miejsce 11. lub niższe daje <span class="font-mono font-semibold">0 pkt</span>.
              </p>
            </div>
          </section>
        </div>
        """;
}
