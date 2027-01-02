using System.Globalization;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R5: how a value stands in a line of a data profile. A line ends with a line feed and its fields are separated by one
/// space. So a control character is written as <c>\u</c> and four hexadecimal digits, and in a key, which is not always the last
/// field of its line, a space is too. A backslash is written so in both, so that what is written can be read back.
/// </summary>
internal static class ProfileText
{
    /// <summary>A value or a shape: the last field of a line.</summary>
    public static string Last(string text) => Written(text, c => c == '\\' || char.IsControl(c));

    /// <summary>A key, with fields after it.</summary>
    public static string Key(string text) => Written(text, c => c is ' ' or '\\' || char.IsControl(c));

    /// <summary>A date, or the word that stands for one that is not there.</summary>
    public static string DateOrNone(DateOnly? date) => date is { } day ? Member.Written(day) : "none";

    public static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static string Written(string text, Func<char, bool> escaped) =>
        !text.Any(escaped) ? text : string.Concat(text.Select(c => escaped(c) ? $"\\u{((int)c).ToString("x4", CultureInfo.InvariantCulture)}" : c.ToString()));
}
