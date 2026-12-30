using System.Globalization;

namespace MyBank.Migration.Extract.Domain;

/// <summary>MG2 R12: what a text is, as a tax number.</summary>
internal enum TaxNumberSpelling
{
    /// <summary>A tax number as it stands.</summary>
    Read,

    /// <summary>None as it stands, and one when every hyphen is taken out.</summary>
    Spelled,

    /// <summary>Eight or nine digits, hyphens aside, that are no tax number.</summary>
    Fails,

    /// <summary>Anything else.</summary>
    Text,
}

/// <summary>
/// MG2 R12: a tax number, as the legacy side reads it, by the five steps of PE4 R9. The new core's tax rule reads the number again
/// when a load brings it, and is the one that decides. A class and not a record: nothing here writes the number by itself (R8).
/// </summary>
internal sealed class TaxNumber
{
    /// <summary>The name of the one identifier type that holds a tax number in the legacy bank (MG6 R6).</summary>
    public const string IdentifierType = "IRD number";

    private const int Lowest = 10_000_000;
    private const int Highest = 200_000_000;
    private const int Divisor = 11;

    /// <summary>What is no check digit: the second weights are tried, and then the text is none.</summary>
    private const int NoDigit = 10;

    /// <summary>The weights of the eight digits before the check digit, from the left.</summary>
    private static readonly int[] FirstWeights = [3, 2, 7, 6, 5, 4, 3, 2];

    private static readonly int[] SecondWeights = [7, 4, 3, 2, 5, 2, 7, 6];

    private TaxNumber(TaxNumberSpelling spelling, string? number) => (Spelling, Number) = (spelling, number);

    public TaxNumberSpelling Spelling { get; }

    /// <summary>The number as its digits, with no zero before them, when the text is read or spelled. Otherwise null.</summary>
    public string? Number { get; }

    public static TaxNumber Of(string text)
    {
        var digits = text.Replace("-", string.Empty, StringComparison.Ordinal);
        if (digits.Length is not (8 or 9) || !digits.All(char.IsAsciiDigit))
        {
            return new TaxNumber(TaxNumberSpelling.Text, null);
        }

        return NumberOf(digits) is not { } number ? new TaxNumber(TaxNumberSpelling.Fails, null)
            : new TaxNumber(digits == text ? TaxNumberSpelling.Read : TaxNumberSpelling.Spelled, number);
    }

    private static string? NumberOf(string digits)
    {
        var number = int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
        if (number is < Lowest or > Highest)
        {
            return null;
        }

        var nine = digits.PadLeft(9, '0');
        var check = CheckDigit(nine, FirstWeights) is var first && first != NoDigit ? first : CheckDigit(nine, SecondWeights);
        return check == nine[^1] - '0' ? number.ToString(CultureInfo.InvariantCulture) : null;
    }

    /// <summary>What the weights make of the first eight digits: a check digit, or ten, which is none.</summary>
    private static int CheckDigit(string nine, int[] weights)
    {
        var remainder = nine.Zip(weights, (digit, weight) => (digit - '0') * weight).Sum() % Divisor;
        return remainder == 0 ? 0 : Divisor - remainder;
    }
}
