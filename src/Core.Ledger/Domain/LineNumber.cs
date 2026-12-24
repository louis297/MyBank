using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The number of a posting line among the lines of the account that it names, from 1 (ADR 0008 point 12, CL3 R18). It is not the place
/// of the line in its posting. The ledger writes the one that it is given.
/// </summary>
public sealed record LineNumber
{
    private LineNumber(long value) => Value = value;

    public long Value { get; }

    /// <summary>The line number, a whole number from 1. False when the number is none.</summary>
    public static bool TryOf(long value, [NotNullWhen(true)] out LineNumber? lineNumber)
    {
        lineNumber = value >= 1 ? new LineNumber(value) : null;
        return lineNumber is not null;
    }

    /// <summary>The line number. Throws when the number is none.</summary>
    public static LineNumber Of(long value) =>
        TryOf(value, out var lineNumber) ? lineNumber : throw new ArgumentOutOfRangeException(nameof(value), value, "A line number is 1 or above.");

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
