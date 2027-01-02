using System.Diagnostics;
using System.Globalization;
using MyBank.Migration.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>
/// MG5 R39: what a load, a reconciliation and the first closes cost with a bank of 100,000 accounts. It runs only when it is asked for, and writes how long each took. No
/// time is tested: it holds that the reconciliation passes, and that the checks of the books do.
/// </summary>
[NonParallelizable]
public sealed class CostTests : LoadFixture
{
    private const string Variable = "MYBANK_TEST_MIGRATION_COST";
    private const int Customers = 50_000;
    private const int Accounts = 100_000;
    private const int Unused = 20_000;
    private const int WithAHold = 10_000;

    [Test]
    public async Task A_bank_of_100000_accounts_is_loaded_reconciled_and_closed_twice()
    {
        if (Environment.GetEnvironmentVariable(Variable) != "yes")
        {
            Assert.Ignore($"{Variable} does not hold yes.");
        }

        var core = new CoreToLoad { First = BusinessDate.Of(2026, 12, 31) };
        core.Products["SNZD-OLD"] = core.Products["SNZD-OLD"] with { DormancyDays = 365 };
        core.Products.Remove("SUSD");
        await Make(core);
        LargePackage.Write("2026-12-30", Customers, Accounts, Unused, WithAHold).Write(Folder);

        var began = Stopwatch.GetTimestamp();
        Calls? calls = null;
        Assert.That(await LoadAgain(Folder, around: its => calls = new Calls(its)), Is.Zero, Error);
        Say("load", Stopwatch.GetElapsedTime(began));
        foreach (var (kind, (number, took)) in calls!.Times)
        {
            Say($"load, {number} calls of {kind}", took);
        }

        began = Stopwatch.GetTimestamp();
        Assert.That(await Reconcile(), Is.Zero, Error);
        Say("reconcile", Stopwatch.GetElapsedTime(began));

        foreach (var date in new[] { "2026-12-31", "2027-01-01" })
        {
            began = Stopwatch.GetTimestamp();
            await Database.MoveTheBusinessDateOn(1);
            Say($"close of {date}", Stopwatch.GetElapsedTime(began));
            foreach (var step in await Rows(
                $"SELECT CONCAT(b.Step, ', ', e.Counted, ' counted: ', FORMAT(DATEDIFF(millisecond, b.BegunAt, e.EndedAt) / 1000.0, 'N1', 'en-NZ'), ' s') FROM core.EodStepBegun b JOIN core.EodStepEnded e ON e.EodStepId = b.EodStepId WHERE b.BusinessDate = '{date}' ORDER BY b.EodStepId"))
            {
                Write($"  {step}");
            }
        }

        Assert.That(await Rows("SELECT COUNT(*) FROM core.AccountBalance WHERE AccountState = N'dormant'"), Is.EqualTo(new[] { $"{Unused}" }));
        Assert.That(await Rows("SELECT COUNT(*) FROM core.InterestPayment"), Is.EqualTo(new[] { $"{Accounts}" }));
    }

    private static void Say(string what, TimeSpan took) => Write($"{what}: {took.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s");

    private static void Write(string line) => TestContext.Out.WriteLine(line);
}
