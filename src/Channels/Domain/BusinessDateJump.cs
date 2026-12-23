using MyBank.Primitives;

namespace MyBank.Channels.Domain;

/// <summary>Whether a business date that the backend gives is a jump (CH10 R31), or one that the bank takes as right.</summary>
public static class BusinessDateJump
{
    /// <summary>
    /// The date that a jump comes from: the latest accepted business date that is not after the given one, when the given one is
    /// more than so many days after it. Null when the bank takes the given date as right.
    /// </summary>
    public static BusinessDate? From(IEnumerable<BusinessDate> accepted, BusinessDate given, int limit)
    {
        var before = accepted.Where(date => date <= given).Select(date => (BusinessDate?)date).Max();
        return before is { } from && given.ToDateOnly().DayNumber - from.ToDateOnly().DayNumber > limit ? from : null;
    }
}
