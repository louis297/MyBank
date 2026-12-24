using System.Buffers;
using System.Globalization;
using System.Text;

namespace MyBank.Core.Accounts.Domain;

/// <summary>What the texts of an account and of a customer have in common.</summary>
internal static class AccountsText
{
    /// <summary>
    /// Whether it is 1 to so many characters, none of them a control character, and none half of one. They are counted in Unicode code
    /// points, as ADR 0006 point 58 counts a text.
    /// </summary>
    public static bool IsText(string? text, int longest)
    {
        var rest = text.AsSpan();
        var length = 0;
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out var rune, out var units) != OperationStatus.Done || Rune.IsControl(rune) || ++length > longest)
            {
                return false;
            }

            rest = rest[units..];
        }

        return length > 0;
    }

    /// <summary>Reads a whole number from 0 that is written as digits, with no sign and no zero before it.</summary>
    public static bool TryDigits(string? text, out long number)
    {
        number = 0;
        return text is "0" || (text is { Length: > 0 } && text[0] != '0' && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number));
    }
}
