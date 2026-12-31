namespace MyBank.Migration.Packages;

/// <summary>MG9 R10: a data file: one record on a line, the lines in the ordinal order of their text, and no key twice.</summary>
internal static class DataFile
{
    public static IReadOnlyList<T> Read<T>(PackageOnDisk files, string file, string key, Func<Place, Members, T> read, Func<T, string> keyOf)
    {
        var (lines, records, keys) = (TextLines.Of(file, files.BytesOf(file)), new List<T>(), new HashSet<string>(StringComparer.Ordinal));
        foreach (var line in lines)
        {
            var record = Members.OfLine(line, members => read(line.At, members));
            if (!keys.Add(keyOf(record)))
            {
                throw line.At.Refused(key, "a line before it has the same.");
            }

            if (records.Count > 0 && string.CompareOrdinal(lines[records.Count - 1].Text, line.Text) > 0)
            {
                throw line.At.Refused(key, "the line is not in the ordinal order of the lines.");
            }

            records.Add(record);
        }

        return records;
    }
}
