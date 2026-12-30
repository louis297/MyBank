using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// MG6 R7: an IRD number that passes: a base, followed by the check digit that Inland Revenue's steps give it (PE4 R9).
/// It is the tooling's own, and shares no code with the bank (ADR 0001 point 48).
/// </summary>
public sealed record TaxNumber
{
    /// <summary>R7: the bases a number is made from.</summary>
    public const int LeastBase = 1_000_000;

    public const int MostBase = 19_999_999;

    /// <summary>PE4 R9: the weights of the eight digits of a base, and those of the second pass.</summary>
    private static readonly int[] Weights = [3, 2, 7, 6, 5, 4, 3, 2];

    private static readonly int[] SecondWeights = [7, 4, 3, 2, 5, 2, 7, 6];

    private TaxNumber(string text) => Text = text;

    /// <summary>The digits, with no zero before them: eight or nine.</summary>
    public string Text { get; }

    /// <summary>MG6 R19: the number with a hyphen before each group of three digits, counted from the right.</summary>
    public string Spelled => $"{Text[..^6]}-{Text[^6..^3]}-{Text[^3..]}";

    /// <summary>MG6 R19: the number with its last digit raised by one, and 9 made 0, which fails the check.</summary>
    public string Failing => Text[..^1] + (char)('0' + ((Text[^1] - '0' + 1) % 10));

    /// <summary>The number of a base, or null when both passes give ten and the base has none.</summary>
    public static TaxNumber? Make(int @base)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(@base, LeastBase);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(@base, MostBase);

        var digit = CheckDigit(@base, Weights);
        if (digit == 10)
        {
            digit = CheckDigit(@base, SecondWeights);
        }

        return digit == 10 ? null : new TaxNumber(((@base * 10) + digit).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>11 less the remainder of the weighted sum by 11, and 0 when there is none.</summary>
    private static int CheckDigit(int @base, int[] weights)
    {
        var sum = 0;
        var rest = @base;
        for (var index = weights.Length - 1; index >= 0; index--)
        {
            sum += rest % 10 * weights[index];
            rest /= 10;
        }

        return (11 - (sum % 11)) % 11;
    }
}
