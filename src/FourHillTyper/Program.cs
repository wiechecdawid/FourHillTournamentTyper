using System.Text.Json;
using System.Text.RegularExpressions;
using FourHillTyper.Data;
using FourHillTyper.Models;
using FourHillTyper.Services;
using FourHillTyper.Views;

var builder = WebApplication.CreateSlimBuilder(args);

var port = Environment.GetEnvironmentVariable("PORT");
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{(string.IsNullOrWhiteSpace(port) ? "8080" : port)}");
}

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default);
});

var dbPath = Environment.GetEnvironmentVariable("TYPER_DB_PATH");
if (string.IsNullOrWhiteSpace(dbPath))
{
    dbPath = Path.Combine(AppContext.BaseDirectory, "data", "typer.db");
}

var inviteCode = Environment.GetEnvironmentVariable("LEAGUE_INVITE_CODE")?.Trim() ?? "";

var repository = new SqliteRepository(dbPath);
repository.Initialize();

var fisHttpClient = new HttpClient
{
    Timeout = TimeSpan.FromSeconds(20)
};

var sheetsOptions = GoogleSheetsBackupOptions.FromEnvironment();

builder.Services.AddSingleton(repository);
builder.Services.AddSingleton(fisHttpClient);
builder.Services.AddSingleton(sheetsOptions);
builder.Services.AddSingleton<GoogleAuthTokenProvider>();
builder.Services.AddSingleton<IGoogleSheetsClient, GoogleSheetsApiClient>();
builder.Services.AddSingleton<GoogleSheetsBackupService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<GoogleSheetsBackupService>());
builder.Services.AddSingleton<FisSyncService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<FisSyncService>());

var app = builder.Build();

app.UseStaticFiles();

const string SessionCookieName = "typer_session";

static bool IsHtmx(HttpContext ctx) =>
    ctx.Request.Headers.ContainsKey("HX-Request");

static UserRecord? ResolveCurrentUser(HttpContext ctx, SqliteRepository repo)
{
    if (!ctx.Request.Cookies.TryGetValue(SessionCookieName, out var rawToken) || string.IsNullOrWhiteSpace(rawToken))
    {
        return null;
    }

    var tokenHash = PasswordHasher.HashToken(rawToken);
    return repo.GetUserBySessionTokenHash(tokenHash, DateTimeOffset.UtcNow);
}

static void SetSessionCookie(HttpContext ctx, SqliteRepository repo, long userId)
{
    var rawToken = PasswordHasher.GenerateSessionToken();
    var tokenHash = PasswordHasher.HashToken(rawToken);
    var expires = DateTimeOffset.UtcNow.AddDays(30);
    repo.CreateSession(tokenHash, userId, expires);

    var isHttps = ctx.Request.IsHttps ||
                  string.Equals(ctx.Request.Headers["X-Forwarded-Proto"], "https", StringComparison.OrdinalIgnoreCase);

    ctx.Response.Cookies.Append(SessionCookieName, rawToken, new CookieOptions
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Secure = isHttps,
        Path = "/",
        Expires = expires,
        IsEssential = true
    });
}

static Task WriteHtmlAsync(HttpContext ctx, string html, int statusCode = StatusCodes.Status200OK)
{
    ctx.Response.StatusCode = statusCode;
    ctx.Response.ContentType = "text/html; charset=utf-8";
    return ctx.Response.WriteAsync(html);
}

app.MapGet("/favicon.ico", (HttpContext ctx) =>
{
    ctx.Response.Redirect("/favicon.svg", permanent: true);
    return Task.CompletedTask;
});

app.MapGet("/healthz", (HttpContext ctx, SqliteRepository repo) =>
{
    var payload = new HealthResponse(
        Status: "ok",
        Events: repo.GetAllEvents().Count,
        Athletes: repo.GetAllAthletes().Count);
    ctx.Response.ContentType = "application/json; charset=utf-8";
    return ctx.Response.WriteAsync(JsonSerializer.Serialize(payload, AppJsonContext.Default.HealthResponse));
});

app.MapGet("/", (HttpContext ctx, SqliteRepository repo) =>
{
    var user = ResolveCurrentUser(ctx, repo);
    var events = repo.GetAllEvents();
    var allPicks = repo.GetAllPredictions();
    var resultsByEvent = repo.GetAllResultsByEvent();

    var userPicksByEvent = new Dictionary<string, List<PredictionEntry>>(StringComparer.Ordinal);
    var usersPerEvent = new Dictionary<string, HashSet<long>>(StringComparer.Ordinal);

    foreach (var p in allPicks)
    {
        if (!usersPerEvent.TryGetValue(p.EventId, out var set))
        {
            set = [];
            usersPerEvent[p.EventId] = set;
        }

        set.Add(p.UserId);

        if (user is not null && p.UserId == user.Id)
        {
            if (!userPicksByEvent.TryGetValue(p.EventId, out var ulist))
            {
                ulist = [];
                userPicksByEvent[p.EventId] = ulist;
            }

            ulist.Add(p);
        }
    }

    var countsByEvent = usersPerEvent.ToDictionary(kv => kv.Key, kv => kv.Value.Count, StringComparer.Ordinal);

    var mainHtml = CalendarView.Render(
        user,
        events,
        userPicksByEvent,
        countsByEvent,
        resultsByEvent,
        DateTimeOffset.UtcNow);

    var full = LayoutView.RenderPage(
        pageTitle: "Kalendarz Turnieju",
        activeTab: "calendar",
        currentUser: user,
        latestSync: repo.GetLatestSyncStatus(),
        mainHtml: mainHtml,
        isHtmxRequest: IsHtmx(ctx));

    return WriteHtmlAsync(ctx, full);
});

app.MapGet("/leaderboard", (HttpContext ctx, SqliteRepository repo) =>
{
    var user = ResolveCurrentUser(ctx, repo);
    var events = repo.GetAllEvents();
    var users = repo.GetAllUsers();
    var results = repo.GetAllResultsByEvent();
    var predictions = repo.GetAllPredictions();

    var entries = ScoringEngine.BuildLeaderboard(users, events, results, predictions);
    var mainHtml = LeaderboardView.Render(entries, user, events);

    var full = LayoutView.RenderPage(
        pageTitle: "Klasyfikacja ligi",
        activeTab: "leaderboard",
        currentUser: user,
        latestSync: repo.GetLatestSyncStatus(),
        mainHtml: mainHtml,
        isHtmxRequest: IsHtmx(ctx));

    return WriteHtmlAsync(ctx, full);
});

app.MapGet("/rules", (HttpContext ctx, SqliteRepository repo) =>
{
    var user = ResolveCurrentUser(ctx, repo);
    var full = LayoutView.RenderPage(
        pageTitle: "Zasady punktacji",
        activeTab: "rules",
        currentUser: user,
        latestSync: repo.GetLatestSyncStatus(),
        mainHtml: RulesView.Render(),
        isHtmxRequest: IsHtmx(ctx));

    return WriteHtmlAsync(ctx, full);
});

app.MapGet("/events/{id}", (HttpContext ctx, SqliteRepository repo) =>
{
    var eventId = ctx.Request.RouteValues["id"]?.ToString() ?? "";
    var ev = repo.GetEventById(eventId);
    if (ev is null)
    {
        ctx.Response.Redirect("/");
        return Task.CompletedTask;
    }

    var user = ResolveCurrentUser(ctx, repo);
    var allEvents = repo.GetAllEvents();
    var userPicks = user is not null ? repo.GetUserPredictions(user.Id, ev.Id) : [];
    var athletes = repo.GetPickerAthletes(userPicks.Select(p => p.CompetitorId));
    var allEventPicks = repo.GetEventPredictions(ev.Id);
    var allUsers = repo.GetAllUsers();
    var results = repo.GetEventResults(ev.Id);

    var mainHtml = EventDetailView.Render(
        ev,
        allEvents,
        user,
        athletes,
        userPicks,
        allEventPicks,
        allUsers,
        results,
        DateTimeOffset.UtcNow);

    var full = LayoutView.RenderPage(
        pageTitle: ev.Title,
        activeTab: "calendar",
        currentUser: user,
        latestSync: repo.GetLatestSyncStatus(),
        mainHtml: mainHtml,
        isHtmxRequest: IsHtmx(ctx));

    return WriteHtmlAsync(ctx, full);
});

app.MapPost("/events/{id}/predict", async (HttpContext ctx, SqliteRepository repo, GoogleSheetsBackupService sheetsBackup) =>
{
    var eventId = ctx.Request.RouteValues["id"]?.ToString() ?? "";
    var ev = repo.GetEventById(eventId);
    if (ev is null)
    {
        ctx.Response.Redirect("/");
        return;
    }

    var user = ResolveCurrentUser(ctx, repo);
    if (user is null)
    {
        if (IsHtmx(ctx))
        {
            ctx.Response.Headers["HX-Redirect"] = "/auth";
        }
        else
        {
            ctx.Response.Redirect("/auth");
        }
        return;
    }

    var nowUtc = DateTimeOffset.UtcNow;
    var athletes = repo.GetAllAthletes();
    var validAthleteIds = athletes.Select(a => a.CompetitorId).ToHashSet();

    string? notice;
    bool isError;

    if (ev.IsLocked(nowUtc))
    {
        notice = "To wydarzenie jest już zamknięte — typów nie można już zmieniać.";
        isError = true;
    }
    else
    {
        var form = await ctx.Request.ReadFormAsync();
        var rawCsv = form["competitorIds"].ToString();
        var parsedIds = new List<int>();
        var seen = new HashSet<int>();

        foreach (var part in rawCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(part, out var cid) && validAthleteIds.Contains(cid) && seen.Add(cid))
            {
                parsedIds.Add(cid);
            }
        }

        if (parsedIds.Count != ev.MaxPicks)
        {
            notice = ev.MaxPicks == 1
                ? "Wybierz 1 skoczka jako zwycięzcę kwalifikacji."
                : $"Uzupełnij wszystkie 10 miejsc 10 różnymi skoczkami (otrzymano {parsedIds.Count}).";
            isError = true;
        }
        else
        {
            repo.SaveUserPredictions(user.Id, ev.Id, parsedIds, nowUtc);
            sheetsBackup.ScheduleExport($"predict:{ev.Id}");
            notice = $"Zapisano typ dla {ev.Title}.";
            isError = false;
        }
    }

    var allEvents = repo.GetAllEvents();
    var userPicks = repo.GetUserPredictions(user.Id, ev.Id);
    var pickerAthletes = repo.GetPickerAthletes(userPicks.Select(p => p.CompetitorId));
    var allEventPicks = repo.GetEventPredictions(ev.Id);
    var allUsers = repo.GetAllUsers();
    var results = repo.GetEventResults(ev.Id);

    var mainHtml = EventDetailView.Render(
        ev,
        allEvents,
        user,
        pickerAthletes,
        userPicks,
        allEventPicks,
        allUsers,
        results,
        nowUtc,
        inlineNotice: notice,
        noticeIsError: isError);

    var full = LayoutView.RenderPage(
        pageTitle: ev.Title,
        activeTab: "calendar",
        currentUser: user,
        latestSync: repo.GetLatestSyncStatus(),
        mainHtml: mainHtml,
        isHtmxRequest: IsHtmx(ctx),
        toastMessage: notice,
        toastIsError: isError);

    await WriteHtmlAsync(ctx, full);
});

app.MapGet("/auth", (HttpContext ctx, SqliteRepository repo) =>
{
    var user = ResolveCurrentUser(ctx, repo);
    if (user is not null && !IsHtmx(ctx))
    {
        ctx.Response.Redirect("/");
        return Task.CompletedTask;
    }

    var mainHtml = AuthView.Render(requireInviteCode: !string.IsNullOrEmpty(inviteCode));
    var full = LayoutView.RenderPage(
        pageTitle: "Logowanie",
        activeTab: "auth",
        currentUser: user,
        latestSync: repo.GetLatestSyncStatus(),
        mainHtml: mainHtml,
        isHtmxRequest: IsHtmx(ctx));

    return WriteHtmlAsync(ctx, full);
});

app.MapPost("/auth/login", async (HttpContext ctx, SqliteRepository repo) =>
{
    var form = await ctx.Request.ReadFormAsync();
    var username = form["username"].ToString().Trim();
    var password = form["password"].ToString();

    var user = repo.GetUserByUsername(username);
    if (user is null || !PasswordHasher.VerifyPassword(password, user.PasswordHash))
    {
        var mainHtml = AuthView.Render(
            requireInviteCode: !string.IsNullOrEmpty(inviteCode),
            errorMessage: "Nieprawidłowa nazwa użytkownika lub hasło.",
            activeMode: "login",
            prefillUsername: username);
        var page = LayoutView.RenderPage("Logowanie", "auth", null, repo.GetLatestSyncStatus(), mainHtml, isHtmxRequest: false);
        await WriteHtmlAsync(ctx, page, StatusCodes.Status401Unauthorized);
        return;
    }

    SetSessionCookie(ctx, repo, user.Id);
    ctx.Response.Redirect("/");
});

app.MapPost("/auth/register", async (HttpContext ctx, SqliteRepository repo, GoogleSheetsBackupService sheetsBackup) =>
{
    var form = await ctx.Request.ReadFormAsync();
    var username = form["username"].ToString().Trim();
    var displayName = form["displayName"].ToString().Trim();
    var password = form["password"].ToString();
    var submittedInvite = form["inviteCode"].ToString().Trim();

    string? error = null;
    if (!string.IsNullOrEmpty(inviteCode) && !string.Equals(submittedInvite, inviteCode, StringComparison.Ordinal))
    {
        error = "Nieprawidłowy kod zaproszenia do ligi.";
    }
    else if (username.Length is < 2 or > 24 || !UsernamePattern.IsValid(username))
    {
        error = "Nazwa użytkownika musi mieć 2–24 znaków i może zawierać litery, cyfry, '_', '-' lub '.'.";
    }
    else if (password.Length < 6)
    {
        error = "Hasło musi mieć co najmniej 6 znaków.";
    }

    if (error is null)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = username;
        }
        else if (displayName.Length > 32)
        {
            displayName = displayName[..32];
        }

        var hash = PasswordHasher.HashPassword(password);
        var created = repo.CreateUser(username, displayName, hash);
        if (created is null)
        {
            error = "Ta nazwa użytkownika jest już zajęta. Wybierz inną nazwę albo się zaloguj.";
        }
        else
        {
            sheetsBackup.ScheduleExport($"register:{created.Username}");
            SetSessionCookie(ctx, repo, created.Id);
            ctx.Response.Redirect("/");
            return;
        }
    }

    var mainHtml = AuthView.Render(
        requireInviteCode: !string.IsNullOrEmpty(inviteCode),
        errorMessage: error,
        activeMode: "register",
        prefillUsername: username,
        prefillDisplayName: displayName);
    var page = LayoutView.RenderPage("Utwórz konto", "auth", null, repo.GetLatestSyncStatus(), mainHtml, isHtmxRequest: false);
    await WriteHtmlAsync(ctx, page, StatusCodes.Status400BadRequest);
});

app.MapPost("/auth/logout", (HttpContext ctx, SqliteRepository repo) =>
{
    if (ctx.Request.Cookies.TryGetValue(SessionCookieName, out var rawToken) && !string.IsNullOrWhiteSpace(rawToken))
    {
        repo.DeleteSession(PasswordHasher.HashToken(rawToken));
    }

    ctx.Response.Cookies.Delete(SessionCookieName, new CookieOptions { Path = "/" });
    ctx.Response.Redirect("/");
    return Task.CompletedTask;
});

app.MapGet("/auth/status", (HttpContext ctx, SqliteRepository repo) =>
{
    ctx.Response.Headers.CacheControl = "no-store";
    ctx.Response.ContentType = "application/json; charset=utf-8";

    var user = ResolveCurrentUser(ctx, repo);
    var payload = new AuthStatusResponse(
        Authenticated: user is not null,
        LoggedOutToastHtml: user is null ? LayoutView.RenderLoggedOutToastCard() : null);

    return ctx.Response.WriteAsync(JsonSerializer.Serialize(payload, AppJsonContext.Default.AuthStatusResponse));
});

app.MapGet("/athletes/nation/{nation}", async (HttpContext ctx, FisSyncService syncService) =>
{
    var rawNation = ctx.Request.RouteValues["nation"]?.ToString() ?? "";
    var normalized = rawNation.Trim().ToUpperInvariant();
    ctx.Response.ContentType = "application/json; charset=utf-8";

    if (!NationCodePattern.IsValid(normalized))
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        var bad = new NationAthletesResponse(normalized, 0, [], "Nieprawidłowy kod kraju.");
        await ctx.Response.WriteAsync(JsonSerializer.Serialize(bad, AppJsonContext.Default.NationAthletesResponse));
        return;
    }

    var (ok, athletes, error) = await syncService.GetOrFetchActiveNationAthletesAsync(normalized, ctx.RequestAborted);
    if (!ok)
    {
        ctx.Response.StatusCode = StatusCodes.Status502BadGateway;
        var fail = new NationAthletesResponse(normalized, 0, [], error ?? "Nie udało się pobrać listy skoczków z FIS.");
        await ctx.Response.WriteAsync(JsonSerializer.Serialize(fail, AppJsonContext.Default.NationAthletesResponse));
        return;
    }

    var dtos = athletes
        .Select(a => new PickerAthleteDto(a.CompetitorId, a.FullName, a.Nation, a.WorldCupRank, a.WorldCupPoints, a.InCoreRoster))
        .ToList();
    var payload = new NationAthletesResponse(normalized, dtos.Count, dtos);
    await ctx.Response.WriteAsync(JsonSerializer.Serialize(payload, AppJsonContext.Default.NationAthletesResponse));
});

app.MapPost("/fis/sync", async (HttpContext ctx, FisSyncService syncService, SqliteRepository repo, GoogleSheetsBackupService sheetsBackup) =>
{
    var (ran, msg) = await syncService.TriggerManualSyncAsync(ctx.RequestAborted);
    if (ran)
    {
        sheetsBackup.ScheduleExport("manual-fis-sync");
    }

    var currentUrl = ctx.Request.Headers["HX-Current-URL"].ToString();
    var currentPath = Uri.TryCreate(currentUrl, UriKind.Absolute, out var parsedUri)
        ? parsedUri.AbsolutePath
        : currentUrl;
    var activeTab = currentPath.StartsWith("/auth", StringComparison.OrdinalIgnoreCase)
        ? "auth"
        : currentPath.Contains("/leaderboard", StringComparison.OrdinalIgnoreCase)
            ? "leaderboard"
            : currentPath.Contains("/rules", StringComparison.OrdinalIgnoreCase)
                ? "rules"
                : "calendar";

    var user = ResolveCurrentUser(ctx, repo);
    var toast = LayoutView.BuildToastContainer(user, activeTab, toastMessage: msg, toastIsError: !ran, includeOob: false);
    var navOob = LayoutView.RenderTopBar(activeTab, user, repo.GetLatestSyncStatus(), includeOob: true);
    await WriteHtmlAsync(ctx, $"{toast}\n{navOob}");
});

app.Run();

internal static partial class UsernamePattern
{
    public static bool IsValid(string input) => AllowedRegex().IsMatch(input);

    [GeneratedRegex(@"^[A-Za-z0-9_.-]{2,24}$")]
    private static partial Regex AllowedRegex();
}

internal static partial class NationCodePattern
{
    public static bool IsValid(string input) => CodeRegex().IsMatch(input);

    [GeneratedRegex(@"^[A-Z]{3}$")]
    private static partial Regex CodeRegex();
}
