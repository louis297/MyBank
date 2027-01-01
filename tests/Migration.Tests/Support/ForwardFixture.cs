using System.Globalization;
using MyBank.Migration.Domain;
using MyBank.Migration.Forwarding;
using MyBank.Primitives;

namespace MyBank.Migration.Tests.Support;

/// <summary>
/// What the tests of a parallel run's verbs share (MG8, test list): a core that took the small package on as at 2026-12-30, and the plans of 2026-12-31 to 2027-01-02,
/// which have the one first day of a month that a run needs. A test writes the steps of a date, and every date that it writes none for has an empty plan.
/// </summary>
public abstract class ForwardFixture : LoadFixture
{
    protected const string AsAt = "2026-12-30";

    protected static readonly BusinessDate First = BusinessDate.Of(2026, 12, 31);
    protected static readonly BusinessDate NewYear = BusinessDate.Of(2027, 1, 1);
    protected static readonly BusinessDate Last = BusinessDate.Of(2027, 1, 2);

    protected string Plans => Path.Combine(Place, "plans");

    [SetUp]
    public void WriteEmptyPlans()
    {
        Variables.Remove("Migration__TransitAccounts__NZD");
        Variables.Remove("Migration__TransitAccounts__USD");
        Variables["Migration__SettlementAccounts__NZD"] = "1010-NZD";
        Variables["Migration__SettlementAccounts__USD"] = "1010-USD";
        Directory.CreateDirectory(Plans);
        foreach (var date in new[] { First, NewYear, Last })
        {
            Plan(date);
        }
    }

    /// <summary>Writes the plan of a date, each step without its generator reference, which is that of its place.</summary>
    protected void Plan(BusinessDate date, params string[] steps) =>
        File.WriteAllText(Path.Combine(Plans, $"{date}.txt"), string.Concat(steps.Select((step, index) => $"{Reference(date, index + 1)} {step}\n")));

    /// <summary>The generator reference of a step.</summary>
    protected static string Reference(BusinessDate date, int number) => string.Create(CultureInfo.InvariantCulture, $"GEN-{date.ToDateOnly():yyyyMMdd}-{number:D5}");

    /// <summary>Makes a core, and has it take the small package on, as the test changed it.</summary>
    protected async Task TakeOn(Action<WrittenPackage>? change = null, Action<CoreToLoad>? core = null)
    {
        var toLoad = new CoreToLoad { First = First };
        core?.Invoke(toLoad);
        await Make(toLoad);
        await LoadInto(change);
    }

    private async Task LoadInto(Action<WrittenPackage>? change)
    {
        var (package, forVerb) = (SmallPackage.Write(AsAt), new Dictionary<string, string?>(Variables));
        change?.Invoke(package);
        Variables["Migration__TransitAccounts__NZD"] = "1090-NZD";
        Variables["Migration__TransitAccounts__USD"] = "1090-USD";
        Assert.That(await Load(package), Is.Zero, Error);
        Variables.Clear();
        foreach (var (name, value) in forVerb)
        {
            Variables.Add(name, value);
        }
    }

    /// <summary>Runs <c>forward</c> with the package and the plans that are there.</summary>
    protected Task<int> Forward() => Run("forward", Folder, Plans);

    /// <summary>Puts something around the core, and waits for nothing.</summary>
    private protected void Around(Func<ICoreOfARun, ICoreOfARun> around, Action<TimeSpan>? paused = null) => Forwarding = new ForwardSetup(
        around,
        (time, _) =>
        {
            paused?.Invoke(time);
            return Task.CompletedTask;
        });

    /// <summary>What the postings under generator references are, one line each, in the order of the references.</summary>
    protected Task<IReadOnlyList<string>> Postings() => Rows("""
        SELECT CONCAT(p.PostingReference, ' ', p.BookingDate, ' ', p.ValueDate, ' ', p.AskedBy, ' ',
            (SELECT STRING_AGG(CONCAT(l.Side, ' ', ISNULL(a.AccountNumber, g.GlAccountNumber), ' ', CONVERT(decimal(19,2), l.Amount)), ' ') WITHIN GROUP (ORDER BY l.Place)
             FROM core.PostingLine l JOIN core.GlAccount g ON g.GlAccountId = l.GlAccountId LEFT JOIN core.Account a ON a.AccountId = l.AccountId WHERE l.PostingId = p.PostingId))
        FROM core.Posting p WHERE p.PostingReference LIKE N'GEN-%' ORDER BY p.PostingReference
        """);

    /// <summary>The holds that were placed or released after the load, with what became of each.</summary>
    protected Task<IReadOnlyList<string>> Holds() => Rows("""
        SELECT CONCAT(a.AccountNumber, ' ', CONVERT(decimal(19,2), h.Amount), ' ', h.Reason COLLATE Latin1_General_100_BIN2, ' by ', h.PlacedBy, ' on ', h.PlacedOn, ISNULL(CONCAT(', released: ', r.Reason COLLATE Latin1_General_100_BIN2, ' by ', r.ReleasedBy, ' on ', r.ReleasedOn), ''))
        FROM core.Hold h JOIN core.Account a ON a.AccountId = h.AccountId LEFT JOIN core.HoldRelease r ON r.HoldId = h.HoldId
        WHERE h.PlacedBy = N'parallel-run' OR r.HoldId IS NOT NULL ORDER BY h.HoldId
        """);

    /// <summary>The state and the balance of an account.</summary>
    protected async Task<string> Held(string account) => (await Rows(
        $"SELECT CONCAT(b.AccountState, ' ', CONVERT(decimal(19,2), b.KeptBalance), ' ', CONVERT(decimal(19,2), b.AmountOnHold)) FROM core.AccountBalance b JOIN core.Account a ON a.AccountId = b.AccountId WHERE a.AccountNumber = N'{account}'")).Single();
}

/// <summary>A core that does something of the test's own before it is asked, by the number of the question from 1.</summary>
internal sealed class CoreOfATest(ICoreOfARun core, Func<int, StepOfARun, AnswerToAStep?>? instead = null) : ICoreOfARun
{
    private int _asked;

    /// <summary>The generator references that were asked, one for each question.</summary>
    public List<string> Asked { get; } = [];

    public Task<AnswerToAStep> Ask(StepOfARun step, CancellationToken cancellationToken)
    {
        Asked.Add(step.Step.Reference.ToString());
        return instead?.Invoke(++_asked, step) is { } answer ? Task.FromResult(answer) : core.Ask(step, cancellationToken);
    }
}
