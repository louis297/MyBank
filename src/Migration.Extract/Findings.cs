namespace MyBank.Migration.Extract;

/// <summary>
/// What an extract is refused for, everything that was found of it (MG4 R10, R14, R20 and R22). Each finding is one
/// line that names what it is about; findings of one kind stand together, with what they mean and the way on.
/// </summary>
internal sealed class Findings
{
    private readonly List<string> _notQuiet = [];

    /// <summary>R10: something that happened after the date was closed.</summary>
    public void NotQuiet(string what) => Add(_notQuiet, what);

    /// <summary>Every finding, with the date the extract would have been as at; or nothing when there is none.</summary>
    public IReadOnlyList<string> Lines(DateOnly asAt)
    {
        var (closed, open) = (Member.Written(asAt), Member.Written(asAt.AddDays(1)));
        return
        [
            .. Section(
                _notQuiet,
                $"Fineract is not quiet: it holds what came after the close of {closed}.",
                $"An extract is made after the advance that closes {closed}, and before anything is booked on {open}."),
        ];
    }

    private static void Add(List<string> findings, string what)
    {
        if (!findings.Contains(what))
        {
            findings.Add(what);
        }
    }

    private static IEnumerable<string> Section(List<string> findings, string means, string wayOn) =>
        findings.Count == 0 ? [] : [means, .. findings.Select(finding => $"  {finding}"), wayOn];
}
