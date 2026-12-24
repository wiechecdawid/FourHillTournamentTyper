using System.Net;
using System.Text.Json.Serialization;

namespace FourHillTyper.Views;

public sealed record PickerAthleteDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("nation")] string Nation,
    [property: JsonPropertyName("wcRank")] int? WcRank,
    [property: JsonPropertyName("wcPts")] int WcPts);

public sealed record HealthResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("events")] int Events,
    [property: JsonPropertyName("athletes")] int Athletes);

[JsonSerializable(typeof(List<PickerAthleteDto>))]
[JsonSerializable(typeof(HealthResponse))]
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
