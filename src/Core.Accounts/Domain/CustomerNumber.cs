using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// The number by which a customer is named (CL2 R6): the letter <c>C</c> and six digits, matched exactly. It takes every such text,
/// also one that the core never issues. A property says whether one is in the range of the core.
/// </summary>
public sealed record CustomerNumber
{
    /// <summary>No number up to that of <c>C100000</c> is issued: those are left to customers who were kept elsewhere before (CL2 R6).</summary>
    private const int BeforeTheFirst = 100_000;

    private const int Last = 999_999;

    private CustomerNumber(string value) => Value = value;

    public string Value { get; }

    /// <summary>Whether it is in the range from which the core issues (MG3 R11). A customer is taken on only with a number that is not.</summary>
    public bool IsInTheRangeOfTheCore => int.Parse(Value.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture) > BeforeTheFirst;

    /// <summary>The number of the text, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out CustomerNumber? number)
    {
        number = text is ['C', .. { Length: 6 } digits] && digits.All(char.IsAsciiDigit) ? new CustomerNumber(text) : null;
        return number is not null;
    }

    /// <summary>The number of the text. Throws when it is none.</summary>
    public static CustomerNumber Of(string text) =>
        TryOf(text, out var number) ? number : throw new ArgumentException("A customer number is the letter C and six digits.", nameof(text));

    /// <summary>The number of the customer that the core opens at this place, from 1, or null when the last number has been issued.</summary>
    public static CustomerNumber? OfSerial(int serial)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(serial, 1);
        return serial > Last - BeforeTheFirst ? null : new CustomerNumber(string.Create(CultureInfo.InvariantCulture, $"C{BeforeTheFirst + serial}"));
    }

    public override string ToString() => Value;
}
