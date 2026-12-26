using System.Globalization;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>
/// The IRD number (PE4 R9), read by the steps of Inland Revenue's "Investment Income Reporting File Upload Specification", section 4.3. It reads the form and
/// the check digit, and does not know whether Inland Revenue has given the number to anyone.
/// </summary>
internal static class IrdNumber
{
    private const int Lowest = 10_000_000;
    private const int Highest = 200_000_000;
    private const int Divisor = 11;

    /// <summary>What is no check digit: the second weights are tried, and then the text is none.</summary>
    private const int NoDigit = 10;

    /// <summary>The weights of the eight digits of the base, from the left.</summary>
    private static readonly int[] Weights = [3, 2, 7, 6, 5, 4, 3, 2];

    private static readonly int[] SecondWeights = [7, 4, 3, 2, 5, 2, 7, 6];

    /// <summary>The number of a text of eight or nine digits, as digits with no zero before them, or null when it spells none.</summary>
    public static string? Of(string? text)
    {
        if (text is not { Length: 8 or 9 } || !text.All(char.IsAsciiDigit))
        {
            return null;
        }

        var number = int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
        if (number is < Lowest or > Highest)
        {
            return null;
        }

        var digits = text.PadLeft(9, '0');
        var check = CheckDigit(digits, Weights);
        if (check == NoDigit)
        {
            check = CheckDigit(digits, SecondWeights);
        }

        return check != NoDigit && check == digits[^1] - '0' ? number.ToString(CultureInfo.InvariantCulture) : null;
    }

    /// <summary>The check digit that the base gives by these weights, or 10. The base is every digit but the last.</summary>
    private static int CheckDigit(string digits, int[] weights) =>
        (Divisor - (weights.Select((weight, place) => weight * (digits[place] - '0')).Sum() % Divisor)) % Divisor;
}
