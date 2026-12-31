using System.Globalization;

namespace MyBank.Migration.Extract.Domain;

/// <summary>
/// MG9 R1: the number of a migration batch, as the legacy side reads it from an argument: a whole number from 1 to 999,999, in
/// digits, with no sign and no zero before them (MG3 R5). Whether one was loaded, only a load knows (ADR 0010 point 42).
/// </summary>
internal sealed record BatchNumber
{
    private const int Highest = 999_999;

    private BatchNumber(int value) => Value = value;

    public int Value { get; }

    /// <summary>The batch number that a text spells, or null when it spells none.</summary>
    public static BatchNumber? Read(string text) =>
        text is [>= '1' and <= '9', ..] && text.All(char.IsAsciiDigit) && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value <= Highest
            ? new BatchNumber(value)
            : null;
}
