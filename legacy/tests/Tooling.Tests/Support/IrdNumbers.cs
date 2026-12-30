namespace MyBank.Legacy.Tooling.Tests;

/// <summary>The test's own copy of the steps of PE4 R9, by which a text is an IRD number or is none.</summary>
public static class IrdNumbers
{
    private static readonly int[] First = [3, 2, 7, 6, 5, 4, 3, 2];
    private static readonly int[] Second = [7, 4, 3, 2, 5, 2, 7, 6];

    public static bool Passes(string text)
    {
        if (text.Length is not (8 or 9) || text.Any(character => character is < '0' or > '9'))
        {
            return false;
        }

        var number = int.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        return number is >= 10_000_000 and <= 200_000_000 && CheckDigit(number / 10) == number % 10;
    }

    /// <summary>Steps 3 and 4: the calculated check digit of a base, or null when it is ten twice.</summary>
    public static int? CheckDigit(int @base)
    {
        foreach (var weights in new[] { First, Second })
        {
            var remainder = @base.ToString("D8", System.Globalization.CultureInfo.InvariantCulture).Select((digit, index) => (digit - '0') * weights[index]).Sum() % 11;
            if (remainder != 1)
            {
                return remainder == 0 ? 0 : 11 - remainder;
            }
        }

        return null;
    }
}
