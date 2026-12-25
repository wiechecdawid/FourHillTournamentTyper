using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using FourHillTyper.Models;

namespace FourHillTyper.Services;

public sealed record ParsedScheduleItem(
    int FisRaceId,
    DateTimeOffset? StartsAtUtc,
    DateOnly? RaceDateCet,
    string? FisCodex,
    bool IsCancelled,
    string? Gender = null,
    string? CategoryCode = null,
    string? DisciplineTitle = null)
{
    public bool IsMensIndividualReplacementCandidate =>
        string.Equals(Gender, "M", StringComparison.OrdinalIgnoreCase) &&
        (string.Equals(CategoryCode, "WC", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(CategoryCode, "QUA", StringComparison.OrdinalIgnoreCase)) &&
        !string.IsNullOrWhiteSpace(DisciplineTitle) &&
        !DisciplineTitle.Contains("Team", StringComparison.OrdinalIgnoreCase) &&
        !DisciplineTitle.Contains("Mixed", StringComparison.OrdinalIgnoreCase) &&
        (StartsAtUtc.HasValue || RaceDateCet.HasValue);
}

public sealed record ParsedRacePage(
    bool HasOfficialResults,
    IReadOnlyList<(AthleteRecord Athlete, int Rank, string PointsText)> RankedResults,
    IReadOnlyList<AthleteRecord> DiscoveredAthletes);

public static partial class FisHtmlParser
{
    public static IReadOnlyList<AthleteRecord> ParseCupStandings(string html, bool includeWcStats)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return [];
        }

        var results = new List<AthleteRecord>();
        var seen = new HashSet<int>();

        foreach (Match rowMatch in TableRowRegex().Matches(html))
        {
            var rowHtml = rowMatch.Value;
            var compMatch = CompetitorIdRegex().Match(rowHtml);
            if (!compMatch.Success || !int.TryParse(compMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var competitorId))
            {
                continue;
            }

            if (!seen.Add(competitorId))
            {
                continue;
            }

            var nameMatch = CupAthleteNameRegex().Match(rowHtml);
            if (!nameMatch.Success)
            {
                continue;
            }

            var fullName = NormalizeText(nameMatch.Groups[1].Value);
            if (string.IsNullOrEmpty(fullName))
            {
                continue;
            }

            var nationMatch = NationShortRegex().Match(rowHtml);
            var nation = nationMatch.Success ? NormalizeText(nationMatch.Groups[1].Value) : "";

            int? wcRank = null;
            var wcPoints = 0;

            if (includeWcStats)
            {
                var rightBoldMatches = RightBoldNumberRegex().Matches(rowHtml);
                if (rightBoldMatches.Count >= 2)
                {
                    if (int.TryParse(rightBoldMatches[0].Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var r))
                    {
                        wcRank = r;
                    }

                    if (int.TryParse(rightBoldMatches[1].Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pts))
                    {
                        wcPoints = pts;
                    }
                }
            }

            results.Add(new AthleteRecord(
                CompetitorId: competitorId,
                FisCode: "",
                FullName: fullName,
                Nation: nation,
                WorldCupRank: wcRank,
                WorldCupPoints: wcPoints));
        }

        return results;
    }

    public static IReadOnlyList<ParsedScheduleItem> ParseEventSchedule(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return [];
        }

        var items = new Dictionary<int, ParsedScheduleItem>();

        foreach (Match raceLink in EventRaceLinkRegex().Matches(html))
        {
            if (!int.TryParse(raceLink.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var raceId))
            {
                continue;
            }

            if (items.ContainsKey(raceId))
            {
                continue;
            }

            var rowStart = html.LastIndexOf("<div class=\"table-row", raceLink.Index, StringComparison.OrdinalIgnoreCase);
            if (rowStart < 0)
            {
                rowStart = Math.Max(0, raceLink.Index - 200);
            }

            var nextRow = html.IndexOf("<div class=\"table-row", raceLink.Index, StringComparison.OrdinalIgnoreCase);
            var rowEnd = Math.Min(html.Length, rowStart + 12000);
            if (nextRow > 0 && nextRow < rowEnd)
            {
                rowEnd = nextRow;
            }

            var chunk = html[rowStart..rowEnd];

            var isCancelled = chunk.Contains("title=\"Cancelled\"", StringComparison.OrdinalIgnoreCase);

            string? codex = null;
            var codexMatch = CodexAnchorRegex().Match(chunk);
            if (codexMatch.Success && int.TryParse(codexMatch.Groups[1].Value, out var parsedRace) && parsedRace == raceId)
            {
                codex = codexMatch.Groups[2].Value.Trim();
            }

            DateTimeOffset? startsAtUtc = null;
            DateOnly? raceDateCet = null;

            foreach (Match tzMatch in TimezoneDivRegex().Matches(chunk))
            {
                var divTag = tzMatch.Value;
                var isoAttr = ExtractAttribute(divTag, "data-iso-date");
                var dateAttr = ExtractAttribute(divTag, "data-date");
                var timeAttr = ExtractAttribute(divTag, "data-time");

                if (raceDateCet is null &&
                    !string.IsNullOrWhiteSpace(dateAttr) &&
                    DateOnly.TryParseExact(dateAttr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dOnly))
                {
                    raceDateCet = dOnly;
                }

                if (startsAtUtc is not null)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(isoAttr) &&
                    isoAttr.Contains('T', StringComparison.Ordinal) &&
                    DateTimeOffset.TryParse(isoAttr, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedIso))
                {
                    startsAtUtc = parsedIso.ToUniversalTime();
                }
                else if (!string.IsNullOrWhiteSpace(dateAttr) && !string.IsNullOrWhiteSpace(timeAttr))
                {
                    var dateParts = dateAttr.Split('-');
                    var timeParts = timeAttr.Split(':');
                    if (dateParts.Length == 3 && timeParts.Length >= 2 &&
                        int.TryParse(dateParts[0], out var y) &&
                        int.TryParse(dateParts[1], out var m) &&
                        int.TryParse(dateParts[2], out var d) &&
                        int.TryParse(timeParts[0], out var hh) &&
                        int.TryParse(timeParts[1], out var mm))
                    {
                        startsAtUtc = CentralEuropeanTime.FromLocalCet(y, m, d, hh, mm);
                    }
                }
            }

            var genderMatch = BiographyGenderRegex().Match(chunk);
            var gender = genderMatch.Success ? genderMatch.Groups[1].Value.Trim().ToUpperInvariant() : null;

            var catMatch = ScheduleCategoryRegex().Match(chunk);
            var categoryCode = catMatch.Success ? catMatch.Groups[1].Value.Trim().ToUpperInvariant() : null;

            var clipMatch = ScheduleClipRegex().Match(chunk);
            var disciplineTitle = clipMatch.Success ? NormalizeText(clipMatch.Groups[1].Value) : null;

            items[raceId] = new ParsedScheduleItem(
                raceId,
                startsAtUtc,
                raceDateCet,
                codex,
                isCancelled,
                gender,
                categoryCode,
                disciplineTitle);
        }

        return [.. items.Values];
    }

    public static ParsedRacePage ParseRaceResults(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return new ParsedRacePage(false, [], []);
        }

        var bodyIdx = html.IndexOf("id=\"events-info-results\"", StringComparison.OrdinalIgnoreCase);
        if (bodyIdx < 0)
        {
            return new ParsedRacePage(false, [], []);
        }

        // Check header ahead of #events-info-results to confirm "Rank" and "Points" columns exist (distinguishes results from startlists)
        var headerStart = Math.Max(0, bodyIdx - 3500);
        var headerChunk = html.Substring(headerStart, bodyIdx - headerStart);
        var hasRankHeader = headerChunk.Contains("Rank", StringComparison.OrdinalIgnoreCase);
        var hasPointsHeader = headerChunk.Contains("Tot. Points", StringComparison.OrdinalIgnoreCase)
                           || headerChunk.Contains("Points", StringComparison.OrdinalIgnoreCase);

        var bodyHtml = html[bodyIdx..];
        // Stop before any secondary table (e.g. "Not qualified" / "Did not start" / "Disqualified" separate table__body)
        var nextTableIdx = bodyHtml.IndexOf("id=\"events-info-", 25, StringComparison.OrdinalIgnoreCase);
        if (nextTableIdx > 0)
        {
            bodyHtml = bodyHtml[..nextTableIdx];
        }

        var rankedResults = new List<(AthleteRecord Athlete, int Rank, string PointsText)>();
        var discoveredAthletes = new List<AthleteRecord>();
        var seenCompetitors = new HashSet<int>();

        foreach (Match rowMatch in TableRowRegex().Matches(bodyHtml))
        {
            var rowHtml = rowMatch.Value;
            var compMatch = CompetitorIdRegex().Match(rowHtml);
            if (!compMatch.Success || !int.TryParse(compMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var competitorId))
            {
                continue;
            }

            if (!seenCompetitors.Add(competitorId))
            {
                continue;
            }

            var nameMatch = ResultAthleteNameRegex().Match(rowHtml);
            if (!nameMatch.Success)
            {
                continue;
            }

            var fullName = NormalizeText(nameMatch.Groups[1].Value);
            if (string.IsNullOrEmpty(fullName))
            {
                continue;
            }

            var nationMatch = NationShortRegex().Match(rowHtml);
            var nation = nationMatch.Success ? NormalizeText(nationMatch.Groups[1].Value) : "";

            var fisCodeMatch = FisCodeRegex().Match(rowHtml);
            var fisCode = fisCodeMatch.Success ? NormalizeText(fisCodeMatch.Groups[1].Value) : "";

            var athlete = new AthleteRecord(
                CompetitorId: competitorId,
                FisCode: fisCode,
                FullName: fullName,
                Nation: nation,
                WorldCupRank: null,
                WorldCupPoints: 0);
            discoveredAthletes.Add(athlete);

            var rankMatch = ResultRankRegex().Match(rowHtml);
            var pointsMatch = TotalPointsBlueRegex().Match(rowHtml);

            if (hasRankHeader &&
                hasPointsHeader &&
                rankMatch.Success &&
                pointsMatch.Success &&
                int.TryParse(NormalizeText(rankMatch.Groups[1].Value), NumberStyles.Integer, CultureInfo.InvariantCulture, out var rank) &&
                rank >= 1)
            {
                var pointsText = NormalizeText(pointsMatch.Groups[1].Value);
                if (!string.IsNullOrEmpty(pointsText) && char.IsDigit(pointsText[0]))
                {
                    rankedResults.Add((athlete, rank, pointsText));
                }
            }
        }

        var isOfficial = rankedResults.Count >= 10;
        return new ParsedRacePage(isOfficial, rankedResults, discoveredAthletes);
    }

    public static IReadOnlyList<AthleteRecord> ParseActiveBiographies(string html, string? filterNation = null)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return [];
        }

        var normalizedFilter = string.IsNullOrWhiteSpace(filterNation)
            ? null
            : filterNation.Trim().ToUpperInvariant();

        var results = new List<AthleteRecord>();
        var seen = new HashSet<int>();

        foreach (Match rowMatch in TableRowRegex().Matches(html))
        {
            var rowHtml = rowMatch.Value;

            var compMatch = CompetitorIdRegex().Match(rowHtml);
            if (!compMatch.Success || !int.TryParse(compMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var competitorId))
            {
                continue;
            }

            if (!seen.Add(competitorId))
            {
                continue;
            }

            var statusMatch = BiographyStatusRegex().Match(rowHtml);
            if (!statusMatch.Success)
            {
                continue;
            }

            var statusText = NormalizeText(statusMatch.Groups[1].Value);
            if (!statusText.StartsWith("Active", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var genderMatch = BiographyGenderRegex().Match(rowHtml);
            if (!genderMatch.Success || !string.Equals(genderMatch.Groups[1].Value.Trim(), "M", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var nameMatch = BiographyAthleteNameRegex().Match(rowHtml);
            if (!nameMatch.Success)
            {
                continue;
            }

            var fullName = NormalizeText(nameMatch.Groups[1].Value);
            if (string.IsNullOrEmpty(fullName))
            {
                continue;
            }

            var nationMatch = NationShortRegex().Match(rowHtml);
            if (!nationMatch.Success)
            {
                continue;
            }

            var nation = NormalizeText(nationMatch.Groups[1].Value).ToUpperInvariant();
            if (normalizedFilter is not null && !string.Equals(nation, normalizedFilter, StringComparison.Ordinal))
            {
                continue;
            }

            var fisCodeMatch = BiographyFisCodeRegex().Match(rowHtml);
            var fisCode = fisCodeMatch.Success ? NormalizeText(fisCodeMatch.Groups[1].Value) : "";

            results.Add(new AthleteRecord(
                CompetitorId: competitorId,
                FisCode: fisCode,
                FullName: fullName,
                Nation: nation,
                WorldCupRank: null,
                WorldCupPoints: 0,
                InCoreRoster: false));
        }

        return results;
    }

    private static string? ExtractAttribute(string tag, string attributeName)
    {
        var prefix = attributeName + "=\"";
        var idx = tag.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
        {
            return null;
        }

        idx += prefix.Length;
        var end = tag.IndexOf('"', idx);
        return end < 0 ? null : WebUtility.HtmlDecode(tag[idx..end]).Trim();
    }

    private static string NormalizeText(string raw)
    {
        var stripped = HtmlTagStripRegex().Replace(raw, " ");
        var decoded = WebUtility.HtmlDecode(stripped);
        return MultiWhitespaceRegex().Replace(decoded, " ").Trim();
    }

    [GeneratedRegex(@"<a\s+class=""table-row[^""]*""[^>]*>.*?</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex TableRowRegex();

    [GeneratedRegex(@"competitorid=(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex CompetitorIdRegex();

    [GeneratedRegex(@"<div\s+class=""g-xs-10\s+g-sm-9\s+g-md-4\s+g-lg-4\s+justify-left\s+bold[^""]*"">\s*(.*?)\s*</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex CupAthleteNameRegex();

    [GeneratedRegex(@"<div\s+class=""g-lg\s+g-md\s+g-sm\s+g-xs\s+justify-left\s+bold[^""]*"">\s*(.*?)\s*</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ResultAthleteNameRegex();

    [GeneratedRegex(@"<div\s+class=""g-lg-1\s+g-md-1\s+g-sm-1\s+g-xs-2\s+justify-right\s+pr-1\s+bold[^""]*"">\s*(\d+)\s*</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ResultRankRegex();

    [GeneratedRegex(@"<div\s+class=""g-lg-2\s+g-md-2\s+g-sm-2\s+hidden-xs\s+justify-right\s+gray\s+pr-1[^""]*"">\s*(\d+)\s*</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FisCodeRegex();

    [GeneratedRegex(@"<div\s+class=""[^""]*justify-right\s+blue\s+bold[^""]*"">\s*([0-9]+(?:[.,][0-9]+)?)\s*</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex TotalPointsBlueRegex();

    [GeneratedRegex(@"<span\s+class=""country__name-short"">\s*([A-Za-z]{3})\s*</span>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex NationShortRegex();

    [GeneratedRegex(@"<div\s+class=""[^""]*justify-right\s+bold"">\s*(\d+)\s*</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex RightBoldNumberRegex();

    [GeneratedRegex(@"results\.html\?sectorcode=JP&(?:amp;)?raceid=(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex EventRaceLinkRegex();

    [GeneratedRegex(@"results\.html\?sectorcode=JP&(?:amp;)?raceid=(\d+)""[^>]*>\s*(\d{4})\s*</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex CodexAnchorRegex();

    [GeneratedRegex(@"<div\s+class=""timezone-(?:date|time)""[^>]*>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex TimezoneDivRegex();

    [GeneratedRegex(@">\s*(WC|QUA)\s*<", RegexOptions.IgnoreCase)]
    private static partial Regex ScheduleCategoryRegex();

    [GeneratedRegex(@"<div\s+class=""clip"">\s*(.*?)\s*</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ScheduleClipRegex();

    [GeneratedRegex(@"<div\s+class=""clip-xs"">\s*([^<]+?)\s*</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex BiographyStatusRegex();

    [GeneratedRegex(@"<div\s+class=""gender__item[^""]*"">\s*([A-Za-z])\s*</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex BiographyGenderRegex();

    [GeneratedRegex(@"<div\s+class=""g-lg\s+g-md\s+g-sm\s+g-xs\s+justify-left(?:\s+flex-sm-wrap\s+flex-xs-wrap)?""[^>]*>\s*(.*?)\s*</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex BiographyAthleteNameRegex();

    [GeneratedRegex(@"<div\s+class=""clip-xs"">\s*Active[^<]*</div>\s*</div>\s*<div[^>]*>\s*(\d+)\s*</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex BiographyFisCodeRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagStripRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiWhitespaceRegex();
}
