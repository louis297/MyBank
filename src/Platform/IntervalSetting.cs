using System.Globalization;

namespace MyBank.Platform;

/// <summary>
/// An interval in the configuration of a module: a time span written <c>hh:mm:ss</c>, from 1 second to 1 hour (CH2 R50,
/// CH4 R47, CH9 R27).
/// </summary>
public static class IntervalSetting
{
    private static readonly TimeSpan Shortest = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Longest = TimeSpan.FromHours(1);

    /// <summary>The interval, or null when the text is outside its form.</summary>
    public static TimeSpan? Read(string text) =>
        TimeSpan.TryParseExact(text, @"hh\:mm\:ss", CultureInfo.InvariantCulture, out var interval) && interval >= Shortest && interval <= Longest
            ? interval
            : null;

    /// <summary>The problem of a setting whose text is outside the form, as one line that names the variable.</summary>
    public static string Problem(string key, string whose) =>
        $"{key.Replace(":", "__", StringComparison.Ordinal)}: the interval of {whose} is a time span written hh:mm:ss, from 00:00:01 to 01:00:00.";
}
