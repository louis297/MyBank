using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// The number by which a customer is named (CL2 R6): the letter <c>C</c> and six digits, matched exactly. It takes every such text,
/// also one of the legacy bank's. Only the issuing knows the range of the core.
/// </summary>
public sealed record CustomerNumber
{
    private CustomerNumber(string value) => Value = value;

    public string Value { get; }

    /// <summary>The number of the text, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out CustomerNumber? number) =>
        throw new NotImplementedException();

    /// <summary>The number of the text. Throws when it is none.</summary>
    public static CustomerNumber Of(string text) =>
        TryOf(text, out var number) ? number : throw new ArgumentException("A customer number is the letter C and six digits.", nameof(text));

    /// <summary>The number of the customer that the core opens at this place, from 1, or null when the last number has been issued.</summary>
    public static CustomerNumber? OfSerial(int serial) =>
        throw new NotImplementedException();

    public override string ToString() => Value;
}
