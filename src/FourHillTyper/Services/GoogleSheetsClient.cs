using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FourHillTyper.Views;

namespace FourHillTyper.Services;

public interface IGoogleSheetsClient
{
    Task EnsureTabsExistAsync(string spreadsheetId, IReadOnlyList<string> requiredTabs, CancellationToken ct);
    Task<Dictionary<string, List<List<string>>>> ReadTabsAsync(string spreadsheetId, IReadOnlyList<string> tabTitles, CancellationToken ct);
    Task WriteTabsAsync(string spreadsheetId, IReadOnlyDictionary<string, List<List<string>>> rowsByTab, CancellationToken ct);
}

public sealed class GoogleAuthTokenProvider
{
    private const string SheetsScope = "https://www.googleapis.com/auth/spreadsheets";
    private const string DefaultTokenUri = "https://oauth2.googleapis.com/token";
    private const string MetadataTokenUrl =
        "http://metadata.google.internal/computeMetadata/v1/instance/service-accounts/default/token?scopes=" + SheetsScope;

    private readonly HttpClient _httpClient;
    private readonly ILogger<GoogleAuthTokenProvider> _logger;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    private string? _cachedToken;
    private DateTimeOffset _expiresAtUtc = DateTimeOffset.MinValue;

    public GoogleAuthTokenProvider(HttpClient httpClient, ILogger<GoogleAuthTokenProvider> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(_cachedToken) && DateTimeOffset.UtcNow < _expiresAtUtc - TimeSpan.FromMinutes(2))
        {
            return _cachedToken;
        }

        await _tokenLock.WaitAsync(ct);
        try
        {
            if (!string.IsNullOrEmpty(_cachedToken) && DateTimeOffset.UtcNow < _expiresAtUtc - TimeSpan.FromMinutes(2))
            {
                return _cachedToken;
            }

            var serviceAccount = TryLoadServiceAccount();
            GoogleOAuthTokenResponse? tokenResp;
            if (serviceAccount is not null)
            {
                tokenResp = await ExchangeServiceAccountTokenAsync(serviceAccount, ct);
            }
            else
            {
                tokenResp = await FetchGceMetadataTokenAsync(ct);
            }

            if (tokenResp is null || string.IsNullOrWhiteSpace(tokenResp.AccessToken))
            {
                throw new InvalidOperationException(
                    "Unable to obtain Google OAuth token from GOOGLE_SERVICE_ACCOUNT_JSON, GOOGLE_APPLICATION_CREDENTIALS, or GCE metadata server.");
            }

            _cachedToken = tokenResp.AccessToken;
            var ttlSeconds = Math.Max(60, tokenResp.ExpiresIn);
            _expiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(ttlSeconds);
            return _cachedToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    public static string CreateServiceAccountJwt(
        string clientEmail,
        string privateKeyPem,
        string tokenUri,
        DateTimeOffset nowUtc)
    {
        var iat = nowUtc.ToUnixTimeSeconds();
        var exp = iat + 3600;

        var headerJson = JsonSerializer.SerializeToUtf8Bytes(
            new GoogleJwtHeader("RS256", "JWT"),
            AppJsonContext.Default.GoogleJwtHeader);
        var payloadJson = JsonSerializer.SerializeToUtf8Bytes(
            new GoogleJwtPayload(clientEmail, SheetsScope, tokenUri, iat, exp),
            AppJsonContext.Default.GoogleJwtPayload);

        var unsignedToken = $"{Base64UrlEncode(headerJson)}.{Base64UrlEncode(payloadJson)}";
        var unsignedBytes = Encoding.ASCII.GetBytes(unsignedToken);

        using var rsa = RSA.Create();
        rsa.ImportFromPem(privateKeyPem);
        var signature = rsa.SignData(unsignedBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{unsignedToken}.{Base64UrlEncode(signature)}";
    }

    private GoogleServiceAccountJson? TryLoadServiceAccount()
    {
        var rawEnv = Environment.GetEnvironmentVariable("GOOGLE_SERVICE_ACCOUNT_JSON")?.Trim();
        if (!string.IsNullOrEmpty(rawEnv))
        {
            var json = rawEnv.StartsWith('{')
                ? rawEnv
                : Encoding.UTF8.GetString(Convert.FromBase64String(rawEnv));
            return JsonSerializer.Deserialize(json, AppJsonContext.Default.GoogleServiceAccountJson);
        }

        var credPath = Environment.GetEnvironmentVariable("GOOGLE_APPLICATION_CREDENTIALS")?.Trim();
        if (!string.IsNullOrEmpty(credPath) && File.Exists(credPath))
        {
            var json = File.ReadAllText(credPath);
            return JsonSerializer.Deserialize(json, AppJsonContext.Default.GoogleServiceAccountJson);
        }

        return null;
    }

    private async Task<GoogleOAuthTokenResponse?> ExchangeServiceAccountTokenAsync(
        GoogleServiceAccountJson sa,
        CancellationToken ct)
    {
        var tokenUri = string.IsNullOrWhiteSpace(sa.TokenUri) ? DefaultTokenUri : sa.TokenUri;
        var jwt = CreateServiceAccountJwt(sa.ClientEmail, sa.PrivateKey, tokenUri, DateTimeOffset.UtcNow);

        using var form = new FormUrlEncodedContent([
            new KeyValuePair<string, string>("grant_type", "urn:ietf:params:oauth:grant-type:jwt-bearer"),
            new KeyValuePair<string, string>("assertion", jwt)
        ]);
        using var resp = await _httpClient.PostAsync(tokenUri, form, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            _logger.LogWarning("Google OAuth token exchange failed ({Status}): {Body}", (int)resp.StatusCode, body);
            throw new HttpRequestException($"Google OAuth token exchange failed with HTTP {(int)resp.StatusCode}.");
        }

        return JsonSerializer.Deserialize(body, AppJsonContext.Default.GoogleOAuthTokenResponse);
    }

    private async Task<GoogleOAuthTokenResponse?> FetchGceMetadataTokenAsync(CancellationToken ct)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(3));

        using var req = new HttpRequestMessage(HttpMethod.Get, MetadataTokenUrl);
        req.Headers.TryAddWithoutValidation("Metadata-Flavor", "Google");

        using var resp = await _httpClient.SendAsync(req, timeoutCts.Token);
        var body = await resp.Content.ReadAsStringAsync(timeoutCts.Token);
        if (!resp.IsSuccessStatusCode)
        {
            _logger.LogWarning("GCE metadata token request failed ({Status}): {Body}", (int)resp.StatusCode, body);
            return null;
        }

        return JsonSerializer.Deserialize(body, AppJsonContext.Default.GoogleOAuthTokenResponse);
    }

    private static string Base64UrlEncode(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}

public sealed class GoogleSheetsApiClient : IGoogleSheetsClient
{
    private const string SheetsApiBase = "https://sheets.googleapis.com/v4/spreadsheets/";

    private readonly HttpClient _httpClient;
    private readonly GoogleAuthTokenProvider _tokenProvider;

    public GoogleSheetsApiClient(HttpClient httpClient, GoogleAuthTokenProvider tokenProvider)
    {
        _httpClient = httpClient;
        _tokenProvider = tokenProvider;
    }

    public async Task EnsureTabsExistAsync(string spreadsheetId, IReadOnlyList<string> requiredTabs, CancellationToken ct)
    {
        var token = await _tokenProvider.GetAccessTokenAsync(ct);
        var metaUrl = $"{SheetsApiBase}{Uri.EscapeDataString(spreadsheetId)}?fields=sheets.properties.title";
        using var getReq = CreateAuthorizedRequest(HttpMethod.Get, metaUrl, token);
        using var getResp = await _httpClient.SendAsync(getReq, ct);
        var metaBody = await getResp.Content.ReadAsStringAsync(ct);
        if (!getResp.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Google Sheets metadata GET failed ({(int)getResp.StatusCode}): {metaBody}");
        }

        var meta = JsonSerializer.Deserialize(metaBody, AppJsonContext.Default.GSheetMetadataResponse);
        var existingTitles = new HashSet<string>(StringComparer.Ordinal);
        if (meta?.Sheets is not null)
        {
            foreach (var s in meta.Sheets)
            {
                if (!string.IsNullOrEmpty(s.Properties?.Title))
                {
                    existingTitles.Add(s.Properties.Title);
                }
            }
        }

        var missing = requiredTabs.Where(t => !existingTitles.Contains(t)).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        var reqPayload = new GSheetStructBatchUpdateRequest(
            missing.Select(title => new GSheetRequestItem(new GSheetAddSheetRequest(new GSheetProperties(title)))).ToList());
        var reqJson = JsonSerializer.Serialize(reqPayload, AppJsonContext.Default.GSheetStructBatchUpdateRequest);
        var batchUrl = $"{SheetsApiBase}{Uri.EscapeDataString(spreadsheetId)}:batchUpdate";
        using var postReq = CreateAuthorizedRequest(HttpMethod.Post, batchUrl, token, reqJson);
        using var postResp = await _httpClient.SendAsync(postReq, ct);
        var postBody = await postResp.Content.ReadAsStringAsync(ct);
        if (!postResp.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Google Sheets addSheet failed ({(int)postResp.StatusCode}): {postBody}");
        }
    }

    public async Task<Dictionary<string, List<List<string>>>> ReadTabsAsync(
        string spreadsheetId,
        IReadOnlyList<string> tabTitles,
        CancellationToken ct)
    {
        var result = new Dictionary<string, List<List<string>>>(StringComparer.Ordinal);
        foreach (var title in tabTitles)
        {
            result[title] = [];
        }

        if (tabTitles.Count == 0)
        {
            return result;
        }

        var token = await _tokenProvider.GetAccessTokenAsync(ct);
        var rangeQuery = string.Join("&", tabTitles.Select(t => $"ranges={Uri.EscapeDataString($"'{EscapeSheetTitle(t)}'!A:Z")}"));
        var url = $"{SheetsApiBase}{Uri.EscapeDataString(spreadsheetId)}/values:batchGet?valueRenderOption=FORMATTED_VALUE&{rangeQuery}";

        using var req = CreateAuthorizedRequest(HttpMethod.Get, url, token);
        using var resp = await _httpClient.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Google Sheets batchGet failed ({(int)resp.StatusCode}): {body}");
        }

        var parsed = JsonSerializer.Deserialize(body, AppJsonContext.Default.GSheetBatchGetValuesResponse);
        if (parsed?.ValueRanges is null)
        {
            return result;
        }

        foreach (var vr in parsed.ValueRanges)
        {
            var tabName = ExtractSheetTitle(vr.Range);
            if (!string.IsNullOrEmpty(tabName))
            {
                result[tabName] = vr.Values ?? [];
            }
        }

        return result;
    }

    public async Task WriteTabsAsync(
        string spreadsheetId,
        IReadOnlyDictionary<string, List<List<string>>> rowsByTab,
        CancellationToken ct)
    {
        if (rowsByTab.Count == 0)
        {
            return;
        }

        var token = await _tokenProvider.GetAccessTokenAsync(ct);

        // 1. Write new rows first with RAW input so formulas aren't interpreted and leading zeros/ISO timestamps stay exact
        var dataRanges = rowsByTab
            .Select(kv => new GSheetValueRange($"'{EscapeSheetTitle(kv.Key)}'!A1", kv.Value))
            .ToList();
        var updatePayload = new GSheetBatchUpdateValuesRequest("RAW", dataRanges);
        var updateJson = JsonSerializer.Serialize(updatePayload, AppJsonContext.Default.GSheetBatchUpdateValuesRequest);
        var updateUrl = $"{SheetsApiBase}{Uri.EscapeDataString(spreadsheetId)}/values:batchUpdate";

        using (var updReq = CreateAuthorizedRequest(HttpMethod.Post, updateUrl, token, updateJson))
        using (var updResp = await _httpClient.SendAsync(updReq, ct))
        {
            var updBody = await updResp.Content.ReadAsStringAsync(ct);
            if (!updResp.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"Google Sheets values:batchUpdate failed ({(int)updResp.StatusCode}): {updBody}");
            }
        }

        // 2. Clear any trailing stale rows left behind from a previously larger snapshot
        var clearRanges = rowsByTab
            .Select(kv => $"'{EscapeSheetTitle(kv.Key)}'!A{kv.Value.Count + 1}:Z")
            .ToList();
        var clearPayload = new GSheetBatchClearValuesRequest(clearRanges);
        var clearJson = JsonSerializer.Serialize(clearPayload, AppJsonContext.Default.GSheetBatchClearValuesRequest);
        var clearUrl = $"{SheetsApiBase}{Uri.EscapeDataString(spreadsheetId)}/values:batchClear";

        using var clrReq = CreateAuthorizedRequest(HttpMethod.Post, clearUrl, token, clearJson);
        using var clrResp = await _httpClient.SendAsync(clrReq, ct);
        var clrBody = await clrResp.Content.ReadAsStringAsync(ct);
        if (!clrResp.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Google Sheets values:batchClear failed ({(int)clrResp.StatusCode}): {clrBody}");
        }
    }

    private static HttpRequestMessage CreateAuthorizedRequest(
        HttpMethod method,
        string url,
        string bearerToken,
        string? jsonBody = null)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        if (jsonBody is not null)
        {
            req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        }

        return req;
    }

    private static string EscapeSheetTitle(string title) => title.Replace("'", "''", StringComparison.Ordinal);

    private static string ExtractSheetTitle(string a1Range)
    {
        var bang = a1Range.IndexOf('!');
        var sheetPart = bang >= 0 ? a1Range[..bang] : a1Range;
        if (sheetPart.Length >= 2 && sheetPart[0] == '\'' && sheetPart[^1] == '\'')
        {
            sheetPart = sheetPart[1..^1].Replace("''", "'", StringComparison.Ordinal);
        }

        return sheetPart;
    }
}
