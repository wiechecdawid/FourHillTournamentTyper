using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FourHillTyper.Views;

public sealed record PickerAthleteDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("nation")] string Nation,
    [property: JsonPropertyName("wcRank")] int? WcRank,
    [property: JsonPropertyName("wcPts")] int WcPts,
    [property: JsonPropertyName("core")] bool Core = true);

public sealed record NationAthletesResponse(
    [property: JsonPropertyName("nation")] string Nation,
    [property: JsonPropertyName("count")] int Count,
    [property: JsonPropertyName("athletes")] List<PickerAthleteDto> Athletes,
    [property: JsonPropertyName("error")] string? Error = null);

public sealed record HealthResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("events")] int Events,
    [property: JsonPropertyName("athletes")] int Athletes);

public sealed record AuthStatusResponse(
    [property: JsonPropertyName("authenticated")] bool Authenticated,
    [property: JsonPropertyName("loggedOutToastHtml")] string? LoggedOutToastHtml = null);

public sealed record GoogleServiceAccountJson(
    [property: JsonPropertyName("client_email")] string ClientEmail,
    [property: JsonPropertyName("private_key")] string PrivateKey,
    [property: JsonPropertyName("token_uri")] string? TokenUri = null);

public sealed record GoogleJwtHeader(
    [property: JsonPropertyName("alg")] string Alg,
    [property: JsonPropertyName("typ")] string Typ);

public sealed record GoogleJwtPayload(
    [property: JsonPropertyName("iss")] string Iss,
    [property: JsonPropertyName("scope")] string Scope,
    [property: JsonPropertyName("aud")] string Aud,
    [property: JsonPropertyName("iat")] long Iat,
    [property: JsonPropertyName("exp")] long Exp);

public sealed record GoogleOAuthTokenResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("token_type")] string? TokenType = null);

public sealed record GSheetMetadataResponse(
    [property: JsonPropertyName("sheets")] List<GSheetEntry>? Sheets = null);

public sealed record GSheetEntry(
    [property: JsonPropertyName("properties")] GSheetProperties? Properties = null);

public sealed record GSheetProperties(
    [property: JsonPropertyName("title")] string? Title = null);

public sealed record GSheetStructBatchUpdateRequest(
    [property: JsonPropertyName("requests")] List<GSheetRequestItem> Requests);

public sealed record GSheetRequestItem(
    [property: JsonPropertyName("addSheet")] GSheetAddSheetRequest AddSheet);

public sealed record GSheetAddSheetRequest(
    [property: JsonPropertyName("properties")] GSheetProperties Properties);

public sealed record GSheetBatchGetValuesResponse(
    [property: JsonPropertyName("valueRanges")] List<GSheetValueRange>? ValueRanges = null);

public sealed record GSheetValueRange(
    [property: JsonPropertyName("range")] string Range,
    [property: JsonPropertyName("values"), JsonConverter(typeof(SheetMatrixConverter))] List<List<string>>? Values = null);

public sealed record GSheetBatchUpdateValuesRequest(
    [property: JsonPropertyName("valueInputOption")] string ValueInputOption,
    [property: JsonPropertyName("data")] List<GSheetValueRange> Data);

public sealed record GSheetBatchClearValuesRequest(
    [property: JsonPropertyName("ranges")] List<string> Ranges);

/// <summary>
/// AOT-safe converter for Google Sheets cell matrices that coerces numbers/booleans/nulls to strings.
/// </summary>
public sealed class SheetMatrixConverter : JsonConverter<List<List<string>>>
{
    public override List<List<string>>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("Expected StartArray for sheet values.");
        }

        var rows = new List<List<string>>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.StartArray)
            {
                reader.Skip();
                continue;
            }

            var row = new List<string>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                row.Add(reader.TokenType switch
                {
                    JsonTokenType.String => reader.GetString() ?? "",
                    JsonTokenType.Number => Encoding.UTF8.GetString(reader.ValueSpan),
                    JsonTokenType.True => "true",
                    JsonTokenType.False => "false",
                    JsonTokenType.Null => "",
                    _ => ""
                });
            }

            rows.Add(row);
        }

        return rows;
    }

    public override void Write(Utf8JsonWriter writer, List<List<string>> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var row in value)
        {
            writer.WriteStartArray();
            foreach (var cell in row)
            {
                writer.WriteStringValue(cell ?? "");
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
    }
}

[JsonSerializable(typeof(List<PickerAthleteDto>))]
[JsonSerializable(typeof(NationAthletesResponse))]
[JsonSerializable(typeof(HealthResponse))]
[JsonSerializable(typeof(AuthStatusResponse))]
[JsonSerializable(typeof(GoogleServiceAccountJson))]
[JsonSerializable(typeof(GoogleJwtHeader))]
[JsonSerializable(typeof(GoogleJwtPayload))]
[JsonSerializable(typeof(GoogleOAuthTokenResponse))]
[JsonSerializable(typeof(GSheetMetadataResponse))]
[JsonSerializable(typeof(GSheetEntry))]
[JsonSerializable(typeof(GSheetProperties))]
[JsonSerializable(typeof(GSheetStructBatchUpdateRequest))]
[JsonSerializable(typeof(GSheetRequestItem))]
[JsonSerializable(typeof(GSheetAddSheetRequest))]
[JsonSerializable(typeof(GSheetBatchGetValuesResponse))]
[JsonSerializable(typeof(GSheetValueRange))]
[JsonSerializable(typeof(GSheetBatchUpdateValuesRequest))]
[JsonSerializable(typeof(GSheetBatchClearValuesRequest))]
public partial class AppJsonContext : JsonSerializerContext;

public static class HtmlHelpers
{
    public static string H(string? value) =>
        string.IsNullOrEmpty(value) ? "" : WebUtility.HtmlEncode(value);

    public static string JsAttr(string? value) =>
        string.IsNullOrEmpty(value) ? "" : WebUtility.HtmlEncode(value).Replace("'", "&#39;", StringComparison.Ordinal);

    public static string NationFlag(string? fisNation) => fisNation?.ToUpperInvariant() switch
    {
        "AUT" => "🇦🇹",
        "GER" => "🇩🇪",
        "NOR" => "🇳🇴",
        "SLO" => "🇸🇮",
        "POL" => "🇵🇱",
        "JPN" => "🇯🇵",
        "SUI" => "🇨🇭",
        "FIN" => "🇫🇮",
        "USA" => "🇺🇸",
        "FRA" => "🇫🇷",
        "ITA" => "🇮🇹",
        "EST" => "🇪🇪",
        "BUL" => "🇧🇬",
        "CZE" => "🇨🇿",
        "KAZ" => "🇰🇿",
        "UKR" => "🇺🇦",
        "CAN" => "🇨🇦",
        "TUR" => "🇹🇷",
        "ROU" => "🇷🇴",
        "SVK" => "🇸🇰",
        "CHN" => "🇨🇳",
        _ => "⛷️"
    };
}
