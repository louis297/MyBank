namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R13: one thing that a data profile looks for, by its word, and the records that it was found on. It says what the
/// files show, and not how a record came to be so, nor what becomes of it (R18).
/// </summary>
internal sealed record ProfileFinding(string Word, IReadOnlyList<string> Found)
{
    /// <summary>The <c>findings</c> line, and one <c>found</c> line for each record, in the ordinal order of the lines.</summary>
    public IEnumerable<string> Lines =>
        [$"findings {Word} {ProfileText.Number(Found.Count)}", .. Found.Select(found => $"found {Word} {found}").Order(StringComparer.Ordinal)];
}
