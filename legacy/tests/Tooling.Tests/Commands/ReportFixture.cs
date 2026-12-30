namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// What the tests of <c>report</c> share (LG5, "Test list"): those of <c>book</c>, and a stand-in that holds the plans
/// of the default bank from 2026-11-01 to 2026-11-10, each booked and advanced, with interest and tax of the test's
/// own making on four accounts, the job ACC_RBAL run since, and the business date 2026-11-11.
/// After each test it checks what holds in every test of LG5: the handler was sent no request that is not a GET
/// (R22), and the time did not move: the report waits for nothing.
/// </summary>
public abstract class ReportFixture : BookFixture
{
    public static readonly DateOnly Tenth = new(2026, 11, 10);
    public static readonly DateOnly Open = Tenth.AddDays(1);

    public static string Page(string list, int offset) => $"GET /{list}?offset={offset}&limit=200&orderBy=id&sortOrder=ASC";

    /// <summary>The interest and the tax of the test's own making, each dated the tenth.</summary>
    protected List<(FakeBank.Account Account, decimal Interest, decimal Tax)> TestInterest { get; } = [];

    [SetUp]
    public void HoldTenDates()
    {
        Bank.Holds(PlansTo(Tenth));
        Bank.BusinessDate = Open;
        var nzd = Bank.Accounts.Values.Where(account => account.Status == 300 && account.ProductId == Bank.Products["SNZD"] && account.Balance > 0m).OrderBy(account => account.Id).Take(3);
        var usd = Bank.Accounts.Values.Where(account => account.Status == 300 && account.ProductId == Bank.Products["SUSD"] && account.Balance > 0m).OrderBy(account => account.Id).Take(1);
        decimal[][] amounts = [[1.23m, 0.22m], [0.45m, 0.08m], [2.00m, 0.35m], [0.67m, 0.12m]];
        foreach (var (account, index) in nzd.Concat(usd).Select((account, index) => (account, index)))
        {
            Bank.AddTransaction(account, FakeBank.InterestPosting, amounts[index][0], Tenth, null);
            Bank.AddTransaction(account, FakeBank.WithholdTax, amounts[index][1], Tenth, null);
            TestInterest.Add((account, amounts[index][0], amounts[index][1]));
        }

        Bank.RunJob();
    }

    [TearDown]
    public void OnlyReadsAndNoTime()
    {
        Assert.That(Bank.Writes.Select(sent => $"{sent.Method} {FakeBank.Below(sent)}"), Is.Empty);
        Assert.That(Time.Elapsed, Is.EqualTo(TimeSpan.Zero));
    }

    protected Task<int> Report() => Run("report");

    /// <summary>
    /// MG6 R37: the reads of the latest journal entry of a GL account: the latest by date, and then, when it has one, the
    /// one with the highest id among those of that date, with its running balance.
    /// </summary>
    protected IEnumerable<string> LatestReads(long id, string glCode)
    {
        yield return $"GET /journalentries?glAccountId={id}&toDate=2026-11-10&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=entry_date&sortOrder=DESC";
        if (Bank.Entries.Where(entry => entry.GlCode == glCode).Select(entry => (DateOnly?)entry.Date).Max() is { } latest)
        {
            yield return $"GET /journalentries?glAccountId={id}&fromDate={Text(latest)}&toDate={Text(latest)}&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=id&sortOrder=DESC&runningBalance=true";
        }
    }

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

    /// <summary>The currency of an account the stand-in holds.</summary>
    protected string CurrencyOf(FakeBank.Account account) => Bank.Products.Single(product => product.Value == account.ProductId).Key[1..];

    /// <summary>The kind of a transaction step, as Fineract names it.</summary>
    protected static string? KindOf(StepKind kind) => kind switch
    {
        StepKind.Deposit => "deposit",
        StepKind.Withdrawal => "withdrawal",
        StepKind.Hold => "onHold",
        StepKind.Release => "release",
        _ => null,
    };

    /// <summary>Every transaction the stand-in holds, as the plans and the test's interest give them.</summary>
    protected IEnumerable<(DateOnly Date, string Kind, string Currency, decimal Amount)> ExpectedTransactions =>
        Steps.Where(held => KindOf(held.Step.Kind) is not null)
            .Select(held => (held.Date, KindOf(held.Step.Kind)!, held.Step.Account!.Currency.Code, FakeBank.Decimal(held.Step.Amount!)))
            .Concat(TestInterest.SelectMany(each => new[]
            {
                (Tenth, "interestPosting", CurrencyOf(each.Account), each.Interest),
                (Tenth, "withholdTax", CurrencyOf(each.Account), each.Tax),
            }));

    public static string Amount(decimal amount) => amount.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Lines of one kind, one for each key, with its count, in ordinal order.</summary>
    protected static IEnumerable<string> Counted(string kind, IEnumerable<string> keys) =>
        keys.GroupBy(key => key).Select(key => $"{kind} {key.Key} {key.Count()}").Order(StringComparer.Ordinal);
}
