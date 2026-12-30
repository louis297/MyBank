using System.Text;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R7: the shape of a text: each run of capital letters is one <c>A</c>, each run of other letters one <c>a</c>, and each
/// run of digits one <c>9</c>. Every other character stays. It says how a text is spelled, and nothing of whose it is.
/// </summary>
internal static class Shape
{
    public static string Of(string text)
    {
        var shape = new StringBuilder();
        Rune? last = null;
        foreach (var character in text.EnumerateRunes())
        {
            Rune? run = Rune.IsUpper(character) ? new Rune('A') : Rune.IsLetter(character) ? new Rune('a') : Rune.IsDigit(character) ? new Rune('9') : null;
            if (run is null || run != last)
            {
                shape.Append(run ?? character);
            }

            last = run;
        }

        return shape.ToString();
    }
}
