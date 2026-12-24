using System.Globalization;

namespace FourHillTyper.Services;

/// <summary>
/// ICU-free Central European Time (CET/CEST, Europe/Berlin, Europe/Vienna, Europe/Warsaw, Europe/Zurich)
/// helper so Native AOT with InvariantGlobalization=true formats and parses Central European schedules accurately.
/// </summary>
public static class CentralEuropeanTime
{
    public static TimeSpan GetUtcOffset(DateTime utcDateTime)
    {
        var year = utcDateTime.Year;
        var dstStartUtc = GetLastSundayOfMonthUtc(year, 3, 1);  // Last Sunday of March at 01:00 UTC
        var dstEndUtc = GetLastSundayOfMonthUtc(year, 10, 1);   // Last Sunday of October at 01:00 UTC

        return utcDateTime >= dstStartUtc && utcDateTime < dstEndUtc
            ? TimeSpan.FromHours(2)
            : TimeSpan.FromHours(1);
    }

    public static DateTimeOffset ToCet(DateTimeOffset utc)
    {
        var utcDt = utc.UtcDateTime;
        var offset = GetUtcOffset(utcDt);
        return utc.ToOffset(offset);
    }

    public static DateTimeOffset FromLocalCet(int year, int month, int day, int hour, int minute)
    {
        var approxUtc = new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified) - TimeSpan.FromHours(1);
        var offset = GetUtcOffset(approxUtc);
        return new DateTimeOffset(year, month, day, hour, minute, 0, offset).ToUniversalTime();
    }

    public static string FormatCet(DateTimeOffset timestampUtc, bool includeYear = false)
    {
        var cet = ToCet(timestampUtc);
        var tzLabel = cet.Offset.Hours == 2 ? "CEST" : "CET";
        var fmt = includeYear ? "dd MMM yyyy, HH:mm" : "ddd, dd MMM · HH:mm";
        return $"{cet.ToString(fmt, CultureInfo.InvariantCulture)} {tzLabel}";
    }

    public static string FormatRelative(DateTimeOffset targetUtc, DateTimeOffset nowUtc)
    {
        var diff = targetUtc - nowUtc;
        if (diff <= TimeSpan.Zero)
        {
            return "Locked";
        }

        if (diff.TotalDays >= 1)
        {
            return $"in {(int)diff.TotalDays}d {diff.Hours}h";
        }

        if (diff.TotalHours >= 1)
        {
            return $"in {diff.Hours}h {diff.Minutes}m";
        }

        return $"in {Math.Max(1, diff.Minutes)}m";
    }

    private static DateTime GetLastSundayOfMonthUtc(int year, int month, int hourUtc)
    {
        var daysInMonth = DateTime.DaysInMonth(year, month);
        var date = new DateTime(year, month, daysInMonth, hourUtc, 0, 0, DateTimeKind.Utc);
        while (date.DayOfWeek != DayOfWeek.Sunday)
        {
            date = date.AddDays(-1);
        }

        return date;
    }
}
