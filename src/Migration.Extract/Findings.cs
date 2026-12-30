namespace MyBank.Migration.Extract;

/// <summary>
/// What an extract is refused for, everything that was found of it (MG4 R10, R14, R20 and R22). Each finding is one
/// line that names what it is about; findings of one kind stand together, with what they mean and the way on.
/// </summary>
internal sealed class Findings
{
    private readonly List<string> _notQuiet = [];
    private readonly List<string> _interest = [];
    private readonly List<string> _notComputed = [];
    private readonly List<string> _keys = [];

    /// <summary>R10: something that happened after the date was closed.</summary>
    public void NotQuiet(string what) => Add(_notQuiet, what);

    /// <summary>R14: an active account whose figure of interest is not as at the date.</summary>
    public void InterestOf(string what) => Add(_interest, what);

    /// <summary>R20: a GL account whose latest entry has no running balance.</summary>
    public void NotComputed(string what) => Add(_notComputed, what);

    /// <summary>R22: a thing that cannot be named, or that has the name of another.</summary>
    public void Key(string what) => Add(_keys, what);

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
            .. Section(
                _interest,
                $"The interest of these active accounts is not as at {closed}.",
                $"The legacy bank works it out in the advance that closes {closed}. It cannot be worked out afterwards."),
            .. Section(
                _notComputed,
                "The latest journal entry of these GL accounts has no running balance yet.",
                $"The job that gives it has not run since the entry was made, so {closed} was not closed by an advance."),
            .. Section(
                _keys,
                "These cannot be named, or cannot be told apart.",
                "A record of an extract is named by its key: an externalId, a shortName or a glCode."),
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
