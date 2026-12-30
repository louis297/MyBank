using System.Globalization;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R2: an amount of an extract, read from its text as a decimal and never through binary floating point. It keeps the
/// text too, with the digits that Fineract gave. It is made only when the decimal is the amount exactly.
/// </summary>
internal sealed record ReadAmount
{
    private ReadAmount(string text, decimal value) => (Text, Value) = (text, value);

    public string Text { get; }

    public decimal Value { get; }

    /// <summary>The amount of a text in the form of MG4 R23, or null when the text is in another form or has more digits than a decimal keeps.</summary>
    public static ReadAmount? Of(string text)
    {
        var digits = text.StartsWith('-') ? text[1..] : text;
        var point = digits.IndexOf('.', StringComparison.Ordinal);
        var (whole, fraction) = point < 0 ? (digits, null) : (digits[..point], digits[(point + 1)..]);
        if (!AreDigits(whole) || (fraction is not null && !AreDigits(fraction))
            || !decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        // A decimal that cannot hold every digit is rounded without a word: it is then written in other digits.
        var end = (fraction ?? string.Empty).TrimEnd('0');
        var start = whole.TrimStart('0');
        var plain = (start.Length == 0 ? "0" : start) + (end.Length == 0 ? string.Empty : $".{end}");
        return Plain(Math.Abs(value)) == plain ? new ReadAmount(text, value) : null;
    }

    /// <summary>MG2, "Rules": an amount as a data profile writes it, with the zeros at its end taken off, and with no point when it is whole.</summary>
    public static string Plain(decimal amount) => amount == 0 ? "0" : amount.ToString("0.############################", CultureInfo.InvariantCulture);

    /// <summary>The decimal places of an amount, the zeros at its end aside.</summary>
    public static int Places(decimal amount)
    {
        var plain = Plain(amount);
        var point = plain.IndexOf('.', StringComparison.Ordinal);
        return point < 0 ? 0 : plain.Length - point - 1;
    }

    private static bool AreDigits(string text) => text.Length > 0 && text.All(char.IsAsciiDigit);
}
