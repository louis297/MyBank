namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// What the tests of <c>report</c> share (LG5, "Test list"): those of <c>book</c>, and a stand-in that holds the plans
/// of the default bank from 2026-11-01 to 2026-11-10, each booked and advanced, with the business date 2026-11-11.
/// After each test it checks what holds in every test of LG5: the handler was sent no request that is not a GET
/// (R22), and the time did not move: the report waits for nothing.
/// </summary>
public abstract class ReportFixture : BookFixture
{
    public static readonly DateOnly Tenth = new(2026, 11, 10);
    public static readonly DateOnly Open = Tenth.AddDays(1);

    public static string Page(string list, int offset) => $"GET /{list}?offset={offset}&limit=200&orderBy=id&sortOrder=ASC";

    [SetUp]
    public void HoldTenDates()
    {
        Bank.Holds(PlansTo(Tenth));
        Bank.BusinessDate = Open;
    }

    [TearDown]
    public void OnlyReadsAndNoTime()
    {
        Assert.That(Bank.Writes.Select(sent => $"{sent.Method} {FakeBank.Below(sent)}"), Is.Empty);
        Assert.That(Time.Elapsed, Is.EqualTo(TimeSpan.Zero));
    }

    protected Task<int> Report() => Run("report");

    /// <summary>The lines the report wrote to standard output, each without its line feed.</summary>
    protected string[] ReportLines => Output.ToString().Split('\n')[..^1];

    /// <summary>The report's lines of one kind.</summary>
    protected IEnumerable<string> LinesOf(string kind) => ReportLines.Where(line => line.StartsWith(kind + " ", StringComparison.Ordinal));

    /// <summary>Every step of the plans up to the tenth, with its plan's date.</summary>
    protected static IEnumerable<(DateOnly Date, Step Step)> Steps =>
        from plan in PlansTo(Tenth)
        from step in plan.Steps
        select (plan.Date, step);

    /// <summary>The accounts the plans open, and whether a plan closed each.</summary>
    protected static IEnumerable<(PlannedAccount Account, bool Closed)> PlannedAccounts
    {
        get
        {
            var closed = Steps.Where(held => held.Step.Kind == StepKind.Close).Select(held => held.Step.Account!.Number).ToHashSet();
            return Steps.Where(held => held.Step.Kind == StepKind.OpenAccount).Select(held => (held.Step.Account!, closed.Contains(held.Step.Account!.Number)));
        }
    }

    protected static IEnumerable<PlannedCustomer> PlannedCustomers =>
        Steps.Where(held => held.Step.Kind == StepKind.OpenCustomer).Select(held => held.Step.Customer!);

    /// <summary>Lines of one kind, one for each key, with its count, in ordinal order.</summary>
    protected static IEnumerable<string> Counted(string kind, IEnumerable<string> keys) =>
        keys.GroupBy(key => key).Select(key => $"{kind} {key.Key} {key.Count()}").Order(StringComparer.Ordinal);
}
