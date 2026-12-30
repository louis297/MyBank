namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R23: an amount as text, the digits of one number of Fineract's JSON: an optional minus sign, digits, and an optional
/// point with digits. It is written as it was read, and offers no arithmetic.
/// </summary>
internal sealed record Amount
{
    private Amount(string text) => Text = text;

    public string Text { get; }

    /// <summary>Whether every digit is a zero.</summary>
    public bool IsZero => Text.All(c => c is '0' or '.' or '-');

    /// <summary>The amount of a JSON number's text, or null when the number is in another form: JSON allows an exponent.</summary>
    public static Amount? Of(string number) => number.All(c => char.IsAsciiDigit(c) || c is '-' or '.') ? new Amount(number) : null;
}
