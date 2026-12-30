using System.Globalization;

namespace MyBank.Migration.Extract.Domain;

/// <summary>
/// MG2 R10: a customer number, as the legacy side reads it: the letter <c>C</c> and six digits, matched exactly (CL2 R6). The
/// new core reads the number again when a load brings it, and is the one that decides.
/// </summary>
internal sealed record CustomerNumber
{
    /// <summary>The highest serial that the new core leaves to others: it issues from C100001 up.</summary>
    private const int LastFree = 100_000;

    private readonly int _serial;

    private CustomerNumber(string text, int serial) => (Text, _serial) = (text, serial);

    public string Text { get; }

    /// <summary>Whether the new core never issues it.</summary>
    public bool IsFree => _serial <= LastFree;

    /// <summary>The customer number that a text spells, or null when it spells none.</summary>
    public static CustomerNumber? Read(string text) =>
        text.Length == 7 && text[0] == 'C' && text.Skip(1).All(char.IsAsciiDigit)
            ? new CustomerNumber(text, int.Parse(text.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture))
            : null;
}
