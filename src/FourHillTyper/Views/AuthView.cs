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
                <label for="input-reg-invite" class="block text-xs font-bold text-slate-700 mb-1">League Invite Code</label>
                <input id="input-reg-invite" name="inviteCode" type="text" required class="form-input" placeholder="Shared invite code" />
              </div>
              """
            : "";

        return $"""
            <div class="max-w-3xl mx-auto py-4">
              <div class="mb-6 text-center">
                <h1 class="text-2xl font-extrabold tracking-tight text-slate-900">Join the Four Hills Typer League</h1>
                <p class="text-sm text-slate-600 mt-1">Sign in to an existing account or register with a username and password.</p>
              </div>

              {errorBanner}

              <div class="grid grid-cols-1 md:grid-cols-2 gap-6">
                <section aria-labelledby="heading-login" class="surface-card p-6 {(activeMode == "login" ? "ring-1 ring-slate-900/10" : "")}">
                  <h2 id="heading-login" class="text-base font-bold text-slate-900 mb-1">Sign In</h2>
                  <p class="text-xs text-slate-500 mb-5">Already registered? Enter your credentials below.</p>

                  <form method="post" action="/auth/login" class="space-y-4">
                    <div>
                      <label for="input-login-username" class="block text-xs font-bold text-slate-700 mb-1">Username</label>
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
                      <label for="input-login-password" class="block text-xs font-bold text-slate-700 mb-1">Password</label>
                      <input id="input-login-password"
                             name="password"
                             type="password"
                             required
                             autocomplete="current-password"
                             class="form-input"
                             placeholder="••••••••" />
                    </div>
                    <button id="btn-login-submit" type="submit" class="btn-primary w-full py-2.5 text-sm">
                      Sign In
                    </button>
                  </form>
                </section>

                <section aria-labelledby="heading-register" class="surface-card p-6 {(activeMode == "register" ? "ring-1 ring-sky-600/30" : "")}">
                  <h2 id="heading-register" class="text-base font-bold text-slate-900 mb-1">Create Account</h2>
                  <p class="text-xs text-slate-500 mb-5">New to the league? Pick a username to start predicting.</p>

                  <form method="post" action="/auth/register" class="space-y-4">
                    <div>
                      <label for="input-reg-username" class="block text-xs font-bold text-slate-700 mb-1">Username</label>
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
                             placeholder="Letters, numbers, _ or -" />
                    </div>
                    <div>
                      <label for="input-reg-display" class="block text-xs font-bold text-slate-700 mb-1">Display Name</label>
                      <input id="input-reg-display"
                             name="displayName"
                             type="text"
                             maxlength="32"
                             value="{(activeMode == "register" ? H(prefillDisplayName) : "")}"
                             class="form-input"
                             placeholder="Shown on standings (optional)" />
                    </div>
                    <div>
                      <label for="input-reg-password" class="block text-xs font-bold text-slate-700 mb-1">Password</label>
                      <input id="input-reg-password"
                             name="password"
                             type="password"
                             required
                             minlength="6"
                             autocomplete="new-password"
                             class="form-input"
                             placeholder="At least 6 characters" />
                    </div>
                    {inviteInput}
                    <button id="btn-register-submit" type="submit" class="btn-secondary w-full py-2.5 text-sm font-bold text-slate-900">
                      Create Account &amp; Enter League
                    </button>
                  </form>
                </section>
              </div>
            </div>
            """;
    }
}
