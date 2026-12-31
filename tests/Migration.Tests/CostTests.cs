using System.Diagnostics;
using System.Globalization;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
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
        Written().Write(Folder);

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

    /// <summary>Two accounts for each customer, each with money and with interest that it had earned.</summary>
    private static WrittenPackage Written()
    {
        var package = new WrittenPackage { AsAt = "2026-12-30" };
        package.AddProduct("SNZD-OLD", "NZD", "3.65");
        foreach (var (taxNumber, place) in TaxNumbers().Take(Customers).Select((number, place) => (number, place)))
        {
            package.AddCustomer(CustomerAt(place), "person", $"Customer {place + 1}", taxNumber, "17.5");
        }

        var held = 0m;
        foreach (var (number, place) in AccountNumbers().Take(Accounts).Select((number, place) => (number, place)))
        {
            var balance = 1_000.37m + (place % 9_000);
            held += balance;
            package.AddAccount(
                number,
                CustomerAt(place / 2),
                "SNZD-OLD",
                balance.ToString(CultureInfo.InvariantCulture),
                $"{1 + (place % 30)}.23456789",
                blocks: null,
                unusedSince: place % (Accounts / Unused) == 1 ? "2025-12-31" : "2026-12-01",
                place % (Accounts / WithAHold) == 0 ? [("25", "Taken on: hold of 2026-12-03")] : [])["firstOpenedOn"] = "2025-11-01";
        }

        package.AddGlBalance("1010-NZD", "asset", "NZD", held.ToString("0.##", CultureInfo.InvariantCulture));
        var total = held.ToString("0.00", CultureInfo.InvariantCulture);
        package.Gl.AddRange([("1010-NZD", "debit", total), ("2010-NZD", "credit", total), ("2030-NZD", "credit", "0.00"), ("5010-NZD", "debit", "0.00")]);
        return package;
    }

    private static string CustomerAt(int place) => $"C{place + 1:D6}";

    /// <summary>Texts that the tax rule reads.</summary>
    private static IEnumerable<string> TaxNumbers()
    {
        var rule = new NewZealandTaxRule();
        return Enumerable.Range(49_000_000, int.MaxValue - 49_000_000).Select(number => number.ToString(CultureInfo.InvariantCulture)).Where(text => rule.Read(text) is not null);
    }

    /// <summary>Texts that the account number rule reads and that are not of its own serials, three for each base: one base in eleven has no check digit.</summary>
    private static IEnumerable<string> AccountNumbers() =>
        from number in Enumerable.Range(0, 500_000)
        where NewZealandAccountNumberRule.OfTheNewCore.Read($"99-0001-{number:D7}-000") is not null
        from suffix in Enumerable.Range(0, 3)
        select $"99-0001-{number:D7}-{suffix:D3}";

    private static void Say(string what, TimeSpan took) => Write($"{what}: {took.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s");

    private static void Write(string line) => TestContext.Out.WriteLine(line);
}
