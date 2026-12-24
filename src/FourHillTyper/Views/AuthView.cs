using static FourHillTyper.Views.HtmlHelpers;

namespace FourHillTyper.Views;

public static class AuthView
{
    public static string Render(
        bool requireInviteCode,
        string? errorMessage = null,
        string activeMode = "login",
        string? prefillUsername = null,
        string? prefillDisplayName = null)
    {
        var errorBanner = string.IsNullOrWhiteSpace(errorMessage)
            ? ""
            : $"""
              <div class="mb-5 px-4 py-3 rounded-lg bg-red-50 border border-red-200 text-xs font-semibold text-red-900">
                {H(errorMessage)}
              </div>
              """;

        var inviteInput = requireInviteCode
            ? """
              <div>
                <label for="input-reg-invite" class="block text-xs font-bold text-slate-700 mb-1">Kod zaproszenia do ligi</label>
                <input id="input-reg-invite" name="inviteCode" type="text" required class="form-input" placeholder="Wspólny kod zaproszenia" />
              </div>
              """
            : "";

        return $"""
            <div class="max-w-3xl mx-auto py-4">
              <div class="mb-6 text-center">
                <h1 class="text-2xl font-extrabold tracking-tight text-slate-900">Dołącz do ligi 4HT Typowanie</h1>
                <p class="text-sm text-slate-600 mt-1">Zaloguj się na istniejące konto albo zarejestruj się za pomocą nazwy użytkownika i hasła.</p>
              </div>

              {errorBanner}

              <div class="grid grid-cols-1 md:grid-cols-2 gap-6">
                <section aria-labelledby="heading-login" class="surface-card p-6 {(activeMode == "login" ? "ring-1 ring-slate-900/10" : "")}">
                  <h2 id="heading-login" class="text-base font-bold text-slate-900 mb-1">Logowanie</h2>
                  <p class="text-xs text-slate-500 mb-5">Masz już konto? Wprowadź dane poniżej.</p>

                  <form method="post" action="/auth/login" class="space-y-4">
                    <div>
                      <label for="input-login-username" class="block text-xs font-bold text-slate-700 mb-1">Nazwa użytkownika</label>
                      <input id="input-login-username"
                             name="username"
                             type="text"
                             required
                             autocomplete="username"
                             value="{(activeMode == "login" ? H(prefillUsername) : "")}"
                             class="form-input"
                             placeholder="e.g. kamil" />
                    </div>
                    <div>
                      <label for="input-login-password" class="block text-xs font-bold text-slate-700 mb-1">Hasło</label>
                      <input id="input-login-password"
                             name="password"
                             type="password"
                             required
                             autocomplete="current-password"
                             class="form-input"
                             placeholder="••••••••" />
                    </div>
                    <button id="btn-login-submit" type="submit" class="btn-primary w-full py-2.5 text-sm">
                      Zaloguj się
                    </button>
                  </form>
                </section>

                <section aria-labelledby="heading-register" class="surface-card p-6 {(activeMode == "register" ? "ring-1 ring-sky-600/30" : "")}">
                  <h2 id="heading-register" class="text-base font-bold text-slate-900 mb-1">Utwórz konto</h2>
                  <p class="text-xs text-slate-500 mb-5">Nowa osoba w lidze? Wybierz nazwę użytkownika i zacznij typować.</p>

                  <form method="post" action="/auth/register" class="space-y-4">
                    <div>
                      <label for="input-reg-username" class="block text-xs font-bold text-slate-700 mb-1">Nazwa użytkownika</label>
                      <input id="input-reg-username"
                             name="username"
                             type="text"
                             required
                             minlength="2"
                             maxlength="24"
                             pattern="[A-Za-z0-9_.-]+"
                             autocomplete="username"
                             value="{(activeMode == "register" ? H(prefillUsername) : "")}"
                             class="form-input"
                             placeholder="Litery, cyfry, _ lub -" />
                    </div>
                    <div>
                      <label for="input-reg-display" class="block text-xs font-bold text-slate-700 mb-1">Nazwa wyświetlana</label>
                      <input id="input-reg-display"
                             name="displayName"
                             type="text"
                             maxlength="32"
                             value="{(activeMode == "register" ? H(prefillDisplayName) : "")}"
                             class="form-input"
                             placeholder="Widoczna w klasyfikacji (opcjonalnie)" />
                    </div>
                    <div>
                      <label for="input-reg-password" class="block text-xs font-bold text-slate-700 mb-1">Hasło</label>
                      <input id="input-reg-password"
                             name="password"
                             type="password"
                             required
                             minlength="6"
                             autocomplete="new-password"
                             class="form-input"
                             placeholder="Co najmniej 6 znaków" />
                    </div>
                    {inviteInput}
                    <button id="btn-register-submit" type="submit" class="btn-secondary w-full py-2.5 text-sm font-bold text-slate-900">
                      Utwórz konto i dołącz do ligi
                    </button>
                  </form>
                </section>
              </div>
            </div>
            """;
    }
}
