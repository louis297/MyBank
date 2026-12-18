namespace MyBank.SchemaApplicator;

/// <summary>One batch of a script, and the line of the script on which it begins.</summary>
internal sealed record Batch(int Line, string Text);

/// <summary>Splits a script into batches at every line that holds only GO (SK2 R13).</summary>
internal static class Batches
{
    /// <summary>
    /// Splits at every line that, apart from spaces and tabs, holds only GO, in any letter case. A batch with
    /// nothing but white space is left out.
    /// </summary>
    public static IReadOnlyList<Batch> Split(string text)
    {
        var lines = text.Split('\n');
        var batches = new List<Batch>();
        var current = new System.Text.StringBuilder();
        var firstLine = 1;

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (IsSeparator(line))
            {
                Add(batches, firstLine, current);
                current.Clear();
                firstLine = i + 2;
                continue;
            }

            current.Append(line);
            if (i < lines.Length - 1)
            {
                current.Append('\n');
            }
        }

        Add(batches, firstLine, current);
        return batches;
    }

    private static bool IsSeparator(string line) =>
        string.Equals(line.Trim(' ', '\t'), "GO", StringComparison.OrdinalIgnoreCase);

    private static void Add(List<Batch> batches, int firstLine, System.Text.StringBuilder text)
    {
        if (!string.IsNullOrWhiteSpace(text.ToString()))
        {
            batches.Add(new Batch(firstLine, text.ToString()));
        }
    }
}
