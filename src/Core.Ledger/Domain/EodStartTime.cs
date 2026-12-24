using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The EOD start time (ADR 0003 point 26, CL1 R11): the time of day, in the bank's time zone, at which the business date of the day
/// before becomes due. It is a time of day to the minute, written <c>HH:mm</c>.
/// </summary>
public sealed record EodStartTime
{
    /// <summary>The midnight that ends the business date: what it is when nothing else is said.</summary>
    public static readonly EodStartTime Midnight = new(TimeOnly.MinValue);

    private EodStartTime(TimeOnly timeOfDay) => TimeOfDay = timeOfDay;

    public TimeOnly TimeOfDay { get; }

    /// <summary>The start time of the text, from <c>00:00</c> to <c>23:59</c>, or false when it is not of that form.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out EodStartTime? startTime)
    {
        startTime = TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var timeOfDay) ? new EodStartTime(timeOfDay) : null;
        return startTime is not null;
    }
}
