namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R2: an extract as it was read: the date it is as at, the SHA-256 of its manifest, and the records of each data file.
/// It is made only by the reader, when the files were held to the manifest and the records to their tables and to each other.
/// </summary>
internal sealed record ExtractAsRead(DateOnly AsAt, string ManifestSha256, IReadOnlyDictionary<string, IReadOnlyList<ReadRecord>> Records);

/// <summary>One record of a data file: a value for each member of its table, each in the form of the table, or null.</summary>
internal sealed class ReadRecord(IReadOnlyDictionary<string, object?> values)
{
    /// <summary>What a member holds: a text, a date, an amount, true or false, a whole number, pairs of texts, or null.</summary>
    public object? this[string member] => values[member];

    public string Text(string member) => TextOrNull(member) ?? throw Missing(member);

    public string? TextOrNull(string member) => (string?)values[member];

    public DateOnly? DateOrNull(string member) => (DateOnly?)values[member];

    public ReadAmount? AmountOrNull(string member) => (ReadAmount?)values[member];

    /// <summary>A figure that Fineract does not give counts as zero (MG2 R15).</summary>
    public decimal Figure(string member) => AmountOrNull(member)?.Value ?? 0;

    public bool? FlagOrNull(string member) => (bool?)values[member];

    public long Whole(string member) => (long)(values[member] ?? throw Missing(member));

    /// <summary>The pairs of an object of texts, in the order in which they stand.</summary>
    public IReadOnlyList<(string Name, string Value)> Pairs(string member) => (IReadOnlyList<(string, string)>)(values[member] ?? throw Missing(member));

    private static InvalidOperationException Missing(string member) => new($"The member {member} is empty.");
}

/// <summary>
/// MG2 R2 and R8: an extract that is refused. The message names the file, the line by its number and the member, and never
/// holds what stands there: it may be a name or a tax number.
/// </summary>
internal sealed class ExtractRefused(string file, int? line, string why)
    : Exception(line is { } number ? FormattableString.Invariant($"{file}, line {number}: {why}.") : $"{file}: {why}.");
