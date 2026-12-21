namespace MyBank.Contract.Tests;

/// <summary>A Markdown file of docs/contracts as the checks read it: its front matter, its headings and its tables.</summary>
public sealed class MarkdownFile
{
    private MarkdownFile(string path, string text)
    {
        Path = path;
        Lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        FrontMatter = ReadFrontMatter(Lines, out var bodyStart);
        BodyStart = bodyStart;
    }

    /// <summary>The path from the root.</summary>
    public string Path { get; }

    public IReadOnlyList<string> Lines { get; }

    /// <summary>The fields of the front matter, or null when the file has none. A list field holds its items.</summary>
    public IReadOnlyDictionary<string, string>? FrontMatter { get; }

    /// <summary>The index of the first line after the front matter.</summary>
    public int BodyStart { get; }

    public static MarkdownFile Read(string root, string path) =>
        new(path, File.ReadAllText(System.IO.Path.Combine(root, path)));

    /// <summary>The headings of a level after the front matter: their text and their line number, counted from 1.</summary>
    public IEnumerable<(string Text, int Line)> Headings(int level)
    {
        var marker = new string('#', level) + " ";
        var inCode = false;
        for (var index = BodyStart; index < Lines.Count; index++)
        {
            var line = Lines[index];
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                inCode = !inCode;
            }
            else if (!inCode && line.StartsWith(marker, StringComparison.Ordinal))
            {
                yield return (line[marker.Length..].Trim(), index + 1);
            }
        }
    }

    /// <summary>Every table after the front matter: its header cells and its rows, each with its line number.</summary>
    public IEnumerable<MarkdownTable> Tables()
    {
        var index = BodyStart;
        while (index < Lines.Count)
        {
            if (!IsTableLine(Lines[index]) || index + 1 >= Lines.Count || !IsTableLine(Lines[index + 1]))
            {
                index++;
                continue;
            }

            var header = Cells(Lines[index]);
            var rows = new List<(IReadOnlyList<string> Cells, int Line)>();
            index += 2;
            while (index < Lines.Count && IsTableLine(Lines[index]))
            {
                rows.Add((Cells(Lines[index]), index + 1));
                index++;
            }

            yield return new MarkdownTable(header, rows);
        }
    }

    private static bool IsTableLine(string line) => line.TrimStart().StartsWith('|');

    private static IReadOnlyList<string> Cells(string line)
    {
        var trimmed = line.Trim();
        trimmed = trimmed.Trim('|');
        return [.. trimmed.Split('|').Select(cell => cell.Trim())];
    }

    private static Dictionary<string, string>? ReadFrontMatter(IReadOnlyList<string> lines, out int bodyStart)
    {
        bodyStart = 0;
        if (lines.Count == 0 || lines[0] != "---")
        {
            return null;
        }

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        string? listField = null;
        for (var index = 1; index < lines.Count; index++)
        {
            var line = lines[index];
            if (line == "---")
            {
                bodyStart = index + 1;
                return fields;
            }

            if (line.StartsWith("  - ", StringComparison.Ordinal) && listField is not null)
            {
                fields[listField] = (fields[listField] + "\n" + line[4..].Trim()).Trim('\n');
                continue;
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0 || line.StartsWith(' '))
            {
                return null;
            }

            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            fields[key] = value.Length > 1 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
            listField = value.Length == 0 ? key : null;
        }

        return null;
    }
}

/// <summary>A table of a Markdown file: its header cells, and its rows with their line numbers.</summary>
public sealed record MarkdownTable(IReadOnlyList<string> Header, IReadOnlyList<(IReadOnlyList<string> Cells, int Line)> Rows);
