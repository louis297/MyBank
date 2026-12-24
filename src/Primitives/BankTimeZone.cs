using System.Diagnostics.CodeAnalysis;

namespace MyBank.Primitives;

/// <summary>
/// The bank's time zone (ADR 0003 points 11 to 13, CL1 R1): the rules of one time zone, found by its id. It turns a time of
/// day on a calendar date into an instant, and an instant into a calendar date. It reads no clock, and it gives and takes no
/// business date: the zone never turns an instant into a booking date or a value date.
/// </summary>
public sealed class BankTimeZone
{
    private readonly TimeZoneInfo _zone;

    private BankTimeZone(TimeZoneInfo zone) => _zone = zone;

    /// <summary>The time zone of the id, such as <c>Pacific/Auckland</c>, or false when the machine has no rules for it.</summary>
    public static bool TryOf(string? id, [NotNullWhen(true)] out BankTimeZone? zone) => throw new NotImplementedException();

    /// <summary>
    /// The instant, with offset zero, at which the time of day comes on the date in the zone. One that occurs twice means its
    /// first occurrence, and one that does not occur the first instant after the gap.
    /// </summary>
    public DateTimeOffset InstantOf(DateOnly date, TimeOnly timeOfDay) => throw new NotImplementedException();

    /// <summary>The calendar date in the zone at the instant.</summary>
    public DateOnly DateAt(DateTimeOffset instant) => throw new NotImplementedException();
}
