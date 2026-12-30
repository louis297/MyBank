using System.Globalization;

namespace MyBank.Migration.Extract.Domain;

/// <summary>
/// MG2 R11: an account number of the bank, as the legacy side reads it: <c>BB-bbbb-AAAAAAA-SSS</c>, with the one bank number and
/// the one branch number, a base below 0990000, and digits that pass New Zealand's check (CL2 R10). It issues nothing. The new
/// core reads the number again when a load brings it, and is the one that decides.
/// </summary>
internal sealed record AccountNumber
{
    private const string Start = "99-0001-";
    private const int BaseLength = 7;
    private const int BasesEndBefore = 990_000;
    private const int Divisor = 11;

    /// <summary>The first serial that the new core issues: a legacy bank's is below it.</summary>
    private const int FirstIssued = 50_000;

    /// <summary>The weights of the sixteen digits, in their order.</summary>
    private static readonly int[] Weights = [0, 0, 6, 3, 7, 9, 0, 10, 5, 8, 4, 2, 1, 0, 0, 0];

    private AccountNumber(string text, int serial) => (Text, Serial) = (text, serial);

    public string Text { get; }

    /// <summary>The first six digits of the base. The seventh is the check digit.</summary>
    public int Serial { get; }

    /// <summary>Whether the new core never issues it.</summary>
    public bool IsFree => Serial < FirstIssued;

    /// <summary>The account number that a text spells, or null when it spells none.</summary>
    public static AccountNumber? Read(string text)
    {
        var parts = text.StartsWith(Start, StringComparison.Ordinal) ? text[Start.Length..].Split('-') : [];
        if (parts is not [{ Length: BaseLength } digits, { Length: 3 } suffix] || !digits.All(char.IsAsciiDigit) || !suffix.All(char.IsAsciiDigit))
        {
            return null;
        }

        var number = int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
        var sum = text.Where(char.IsAsciiDigit).Zip(Weights, (digit, weight) => (digit - '0') * weight).Sum();
        return number < BasesEndBefore && sum % Divisor == 0 ? new AccountNumber(text, number / 10) : null;
    }
}
