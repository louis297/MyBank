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

    public static AccountNumber Of(string? text) =>
        TryOf(text, out var account)
            ? account
            : throw new ArgumentException("An account number is written BB-bbbb-AAAAAAA-SSS, in digits.", nameof(text));

    public static bool TryOf(string? text, [NotNullWhen(true)] out AccountNumber? account)
    {
        account = text is not null && IsSpelling(text) ? new AccountNumber(text) : null;
        return account is not null;
    }

    /// <summary>Two digits, four, seven and three, with a hyphen between each.</summary>
    private static bool IsSpelling(string text)
    {
        const string Form = "00-0000-0000000-000";
        if (text.Length != Form.Length)
        {
            return false;
        }

        for (var at = 0; at < Form.Length; at++)
        {
            var good = Form[at] == '-' ? text[at] == '-' : char.IsAsciiDigit(text[at]);
            if (!good)
            {
                return false;
            }
        }

        return true;
    }

    public override string ToString() => Text;
}
