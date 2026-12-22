using System.Globalization;
using System.Text;

namespace MyBank.Payments.Domain;

/// <summary>
/// The forms of the contract description that a text is held against, a client's (CH4 R11) and an operator's (CH5 R8 and R9)
/// alike: the schemas Id and Text.
/// </summary>
public static class ContractText
{
    /// <summary>1 to 35 characters, each a letter, a digit or a hyphen of ASCII.</summary>
    public static bool IsId(string text) => text.Length is >= 1 and <= 35 && text.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-');

    /// <summary>
    /// One line of 1 to so many Unicode code points: no control character, no separator of lines or paragraphs, and
    /// neither U+FFFE nor U+FFFF.
    /// </summary>
    public static bool IsText(string text, int longest)
    {
        var length = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (++length > longest
                || rune.Value is 0xFFFE or 0xFFFF
                || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                return false;
            }
        }

        return length > 0;
    }
}
