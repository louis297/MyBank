using System.Diagnostics.CodeAnalysis;

namespace MyBank.Backends.Port.Domain;

/// <summary>
/// An account on the port, by its number in the one spelling of the contract, <c>BB-bbbb-AAAAAAA-SSS</c> (CH2 R17).
/// Its check digits are not looked at.
/// </summary>
public sealed record AccountNumber
{
    private AccountNumber(string text) => Text = text;

    public string Text { get; }

    public static AccountNumber Of(string? text) => throw new NotImplementedException();

    public static bool TryOf(string? text, [NotNullWhen(true)] out AccountNumber? account) => throw new NotImplementedException();

    public override string ToString() => Text;
}
