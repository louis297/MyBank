using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Migration.Loading;
using MyBank.Migration.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Migration.Tests;

/// <summary>MG5 R25, R33 and R34: the verb <c>reconcile</c> and its report.</summary>
public sealed class ReconcileTests : LoadFixture
{
    private static readonly AskedBy Local = AskedBy.Of("local");

    /// <summary>The report of the small package in the core that took it on. Only the name of the package and the two SHA-256 of the numbers are put in.</summary>
    private const string Expected = """
        reconciliation 1
        batch 1
        as-at 2026-12-05
        business-date 2026-12-06
        package {package}
        extract eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee
        control-report cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc
        layer counts control-totals core passes 0
        numbers customers {customers} {customers} agrees
        numbers accounts {accounts} {accounts} agrees
        figure customers 8 -2 6 agrees 0
        stated customers CR8 -2
        figure tax-numbers 7 -2 5 agrees 0
        stated tax-numbers CR8 -1
        stated tax-numbers CR10 -1
        figure accounts 15 -5 10 agrees 0
        stated accounts CR1 -2
        stated accounts CR2 -1
        stated accounts CR3 -1
        stated accounts CR4 -1
        figure accounts-by-currency NZD 9 -4 5 agrees 0
        stated accounts-by-currency NZD CR1 -1
        stated accounts-by-currency NZD CR2 -1
        stated accounts-by-currency NZD CR3 -1
        stated accounts-by-currency NZD CR4 -1
        figure accounts-by-currency USD 6 -1 5 agrees 0
        stated accounts-by-currency USD CR1 -1
        stated accounts-by-currency USD CR2 0
        stated accounts-by-currency USD CR3 0
        stated accounts-by-currency USD CR4 0
        figure accounts-in-use SNZD NZD 5 -5 0 agrees 0
        stated accounts-in-use SNZD NZD CR5 -5
        figure accounts-in-use SNZD-OLD NZD 0 5 5 agrees 0
        stated accounts-in-use SNZD-OLD NZD CR5 5
        figure accounts-in-use SUSD USD 5 0 5 agrees 0
        stated accounts-in-use SUSD USD CR5 0
        figure blocks allActivity 1 1 2 agrees 0
        stated blocks allActivity CR6 1
        figure blocks credits 1 -1 0 agrees 0
        stated blocks credits CR6 -1
        figure blocks debits 1 0 1 agrees 0
        figure accounts-on-hold NZD 2 0 2 agrees 0
        figure accounts-on-hold USD 1 0 1 agrees 0
        layer totals control-totals core passes 0
        figure balances NZD 122095.49 -0.88 122094.61 agrees 0
        stated balances NZD CR3 -0.87
        stated balances NZD CR7 -0.01
        figure balances USD 30585.245 0.005 30585.25 agrees 0
        stated balances USD CR3 0
        stated balances USD CR7 0.005
        figure on-hold NZD 134.5 0 134.5 agrees 0
        figure on-hold USD 1.25 0 1.25 agrees 0
        layer records package core passes 0
        compared customers 6 6 0
        compared accounts 10 10 0
        layer trial-balance control-totals core passes 0
        figure gl 1010-NZD debit 122093.29 0 122093.29 agrees 0
        figure gl 1010-USD debit 30585 0 30585 agrees 0
        figure gl 2020-NZD credit 0 314.7 314.7 agrees 0
        stated gl 2020-NZD credit opening-accrued-interest 314.7
        figure gl 2020-USD credit 0 0.15 0.15 agrees 0
        stated gl 2020-USD credit opening-accrued-interest 0.15
        figure gl 2030-NZD credit 0.47 0 0.47 agrees 0
        figure gl 2030-USD credit 0 0 0 agrees 0
        figure gl 5010-NZD debit 2.66 314.7 317.36 agrees 0
        stated gl 5010-NZD debit opening-accrued-interest 314.7
        figure gl 5010-USD debit 0.25 0.15 0.4 agrees 0
        stated gl 5010-USD debit opening-accrued-interest 0.15
        figure deposits NZD 122095.48 0 122095.48 agrees 0
        figure deposits USD 30585.25 0 30585.25 agrees 0
        figure left-out NZD 0.87 0 0.87 agrees 0
        figure left-out USD 0 0 0 agrees 0
        figure transit NZD 1090-NZD 0 0 0 agrees 0
        figure transit USD 1090-USD 0 0 0 agrees 0
        figure debits NZD 122095.95 314.7 122410.65 agrees 0
        stated debits NZD opening-accrued-interest 314.7
        figure debits USD 30585.25 0.15 30585.4 agrees 0
        stated debits USD opening-accrued-interest 0.15
        figure credits NZD 122095.95 314.7 122410.65 agrees 0
        stated credits NZD opening-accrued-interest 314.7
        figure credits USD 30585.25 0.15 30585.4 agrees 0
        stated credits USD opening-accrued-interest 0.15
        layer accrued-interest package+control-totals core passes 0
        compared interest 10 10 0
        figure interest NZD 316.23856789 -1.53 314.70856789 agrees 0
        stated interest NZD CR2 -1.53
        figure interest USD 0.14845678 0 0.14845678 agrees 0
        stated interest USD CR2 0
        core subledger agrees 0
        core interest agrees 0
        result passes

        """;

    [Test]
    public async Task A_core_that_took_the_small_package_on_passes_and_the_report_has_every_line()
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);

        Assert.That(await Reconcile(), Is.Zero, Error);

        Assert.That(OutputLines, Is.EqualTo(new[]
        {
            $"package {WrittenPackage.NameOf(Folder)}", "batch 1", "as-at 2026-12-05",
            "layer counts passes", "layer totals passes", "layer records passes", "layer trial-balance passes", "layer accrued-interest passes", "core passes", "reconciliation passes",
        }));
        Assert.That(Error, Is.Empty);
        var customers = Enumerable.Range(1, 8).Select(number => $"C{number:D6}");
        var accounts = SmallPackage.Write().Records["accounts.jsonl"].Select(account => (string)account["accountNumber"]!).Concat(Enumerable.Range(4, 5).Select(suffix => $"99-0001-0000061-{suffix:D3}"));
        Assert.That(await File.ReadAllTextAsync(Report), Is.EqualTo(Expected
            .Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("{package}", WrittenPackage.NameOf(Folder), StringComparison.Ordinal)
            .Replace("{customers}", WrittenPackage.Sha256OfNumbers(customers), StringComparison.Ordinal)
            .Replace("{accounts}", WrittenPackage.Sha256OfNumbers(accounts), StringComparison.Ordinal)));
    }

    [Test]
    public async Task Two_reports_of_one_core_and_one_of_another_are_the_same_byte_for_byte_and_hold_nothing_of_the_customers()
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);
        Assert.That(await Reconcile(), Is.Zero, Error);
        var first = await File.ReadAllBytesAsync(Report);
        var second = Path.Combine(Place, "second.txt");
        Assert.That(await Reconcile(second), Is.Zero, Error);
        await using var another = await new CoreToLoad().Make();
        Variables["ConnectionStrings__Core"] = another.Core;
        Assert.That(await LoadAgain(Folder, new PageSizes(3, 3, 5_000)), Is.Zero, Error);
        var third = Path.Combine(Place, "third.txt");
        Assert.That(await Reconcile(third), Is.Zero, Error);

        Assert.That(await File.ReadAllBytesAsync(second), Is.EqualTo(first));
        Assert.That(await File.ReadAllBytesAsync(third), Is.EqualTo(first));
        var text = System.Text.Encoding.UTF8.GetString(first);
        foreach (var held in new[] { "David", "Zoë", "Demo", "49091850", "136410132", "Taken on", Place, Folder, Environment.MachineName, "2027" })
        {
            Assert.That(text, Does.Not.Contain(held));
        }
    }

    [Test]
    public async Task On_a_system_that_has_permissions_the_report_is_its_owners_alone()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("This system has no such permissions.");
            return;
        }

        await Make();
        Assert.That(await Load(), Is.Zero, Error);
        Assert.That(await Reconcile(), Is.Zero, Error);

        Assert.That(File.GetUnixFileMode(Report), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite));
    }

    [Test]
    public async Task It_writes_nothing_into_the_database()
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);
        const string rows = "SELECT CONCAT(s.name, '.', t.name, ' ', SUM(p.rows)) FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1) GROUP BY s.name, t.name ORDER BY 1";
        var (books, counts) = (await Books.Of(Database.Core), await Rows(Database.Owner, rows));

        Assert.That(await Reconcile(), Is.Zero, Error);

        Assert.That(await Books.Of(Database.Core), Is.EqualTo(books));
        Assert.That(await Rows(Database.Owner, rows), Is.EqualTo(counts));
        Assert.That(counts, Has.Count.GreaterThan(30), "the tables of the core and of the other modules");
    }

    [Test]
    public async Task A_batch_that_has_not_ended_was_never_begun_or_is_of_another_package_is_refused()
    {
        await Make();
        SmallPackage.Write().Write(Folder);
        await IsRefused("batch 1: it was never begun");

        await LoadAgain(Folder, around: core => new Calls(core, after: call => call == 10 ? throw new KilledException() : Task.CompletedTask));
        await IsRefused("batch 1: it was begun and has not ended");

        var other = SmallPackage.Write();
        other.Customer(SmallPackage.Person)["name"] = "David Whyte";
        Directory.Delete(Folder, recursive: true);
        other.Write(Folder);
        await IsRefused("batch 1: it was begun with another package");
    }

    [Test]
    public async Task A_core_that_has_closed_the_date_of_the_load_is_refused()
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);
        await Database.MoveTheBusinessDateOn(1);

        await IsRefused("business-date: the core has closed 2026-12-06");
    }

    /// <summary>The steps of EOD write while the date closes, and a picture between two of them is not the books as at the close of the day before.</summary>
    [Test]
    public async Task A_core_that_is_closing_the_date_of_the_load_is_refused()
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);
        Assert.That(await Closing.Start(CoreToLoad.LoadedOn, CancellationToken.None), Is.InstanceOf<StartCloseOutcome.Started>());

        await IsRefused("business-date: the core is closing 2026-12-06");
        await Closing.Finish(CoreToLoad.LoadedOn, CancellationToken.None);
    }

    /// <summary>R25: where the report is to lie is looked at before anything is read, so there is neither a package nor a batch.</summary>
    [Test]
    public async Task A_place_where_no_report_may_lie_is_refused_first()
    {
        await Make();
        var there = Path.Combine(Place, "there.txt");
        await File.WriteAllTextAsync(there, "as it was");
        var (tree, extract, package) = (Path.Combine(Place, "tree", "below"), Path.Combine(Place, "extract"), Path.Combine(Place, "a-package"));
        Array.ForEach([tree, extract, package, Path.Combine(Place, "tree", ".git")], folder => Directory.CreateDirectory(folder));
        await File.WriteAllTextAsync(Path.Combine(extract, "extract.json"), "{}");
        await File.WriteAllTextAsync(Path.Combine(package, "control.json"), "{}");

        foreach (var (file, why) in new[]
        {
            (there, "exists"), (Path.Combine(Place, "nowhere", "report.txt"), "does not exist"), (Path.Combine(tree, "report.txt"), "a working tree of git"),
            (Path.Combine(extract, "report.txt"), "the folder of an extract"), (Path.Combine(package, "report.txt"), "the folder of a package"),
        })
        {
            Assert.That(await Reconcile(file), Is.EqualTo(1));
            Assert.That(ErrorLines, Has.Length.EqualTo(1).And.All.Contains(why).And.All.StartsWith(file));
            Assert.That(file == there || !File.Exists(file), Is.True);
        }

        Assert.That(await File.ReadAllTextAsync(there), Is.EqualTo("as it was"));
    }

    /// <summary>R20 and R31: the 0.47 of a GL account that the package does not bring.</summary>
    [Test]
    public async Task A_package_that_does_not_balance_fails_by_what_is_missing_and_every_layer_is_written()
    {
        await Make();
        var package = SmallPackage.Write();
        package.Records["gl-balances.jsonl"].Remove(package.GlBalance("2030-NZD"));
        Assert.That(await Load(package), Is.EqualTo(3), Error);

        await Fails(
            ["trial-balance"],
            "figure gl 2030-NZD credit 0.47 0 0 differs -0.47",
            "figure transit NZD 1090-NZD 0 0 -0.47 differs -0.47",
            "figure debits NZD 122095.95 314.7 122410.18 differs -0.47",
            "figure credits NZD 122095.95 314.7 122410.18 differs -0.47");
    }

    /// <summary>
    /// R37: each control total one too high, and each rule with a line less, one at a time. One core is asked: the record of its batch is given the name of each
    /// package by hand, because the records of the packages are the same.
    /// </summary>
    [Test]
    public async Task Each_control_total_that_is_one_too_high_and_each_rule_that_states_less_is_found_by_its_figure()
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);
        foreach (var (name, change, layers, lines) in ChangedPackages())
        {
            var package = SmallPackage.Write();
            change(package);
            Directory.Delete(Folder, recursive: true);
            package.Write(Folder);
            await Rows(Database.Owner, $"UPDATE core.BatchBegun SET Package = N'{WrittenPackage.NameOf(Folder)}'");
            File.Delete(Report);

            await Fails(layers, lines);
            TestContext.Out.WriteLine($"{name}: found");
        }
    }

    private static IEnumerable<(string Name, Action<WrittenPackage> Change, string[] Layers, string[] Lines)> ChangedPackages()
    {
        yield return Total("customers", totals => Raise(totals["customers"]!, "count"), "counts", "figure customers 9 -2 6 differs -1");
        yield return Total("tax numbers", totals => Raise(totals, "taxNumbersHeld"), "counts", "figure tax-numbers 8 -2 5 differs -1");
        yield return Total("accounts", totals => Raise(totals["accounts"]!, "count"), "counts", "figure accounts 16 -5 10 differs -1");
        yield return Total("accounts in use", totals => Raise(totals["accountsInUse"]![0]!, "count"), "counts", "figure accounts-in-use SNZD NZD 6 -5 0 differs -1");
        yield return Total("blocks", totals => Raise(totals["blocks"]![2]!, "count"), "counts", "figure blocks debits 2 0 1 differs -1");
        yield return Total("accounts of a currency", totals => Raise(totals["balances"]![1]!, "accounts"), "counts", "figure accounts-by-currency USD 7 -1 5 differs -1");
        yield return Total("accounts on hold", totals => Raise(totals["onHold"]![0]!, "accounts"), "counts", "figure accounts-on-hold NZD 3 0 2 differs -1");
        yield return Total("balances", totals => totals["balances"]![0]!["amount"] = "122096.49", "totals", "figure balances NZD 122096.49 -0.88 122094.61 differs -1");
        yield return Total("money on hold", totals => totals["onHold"]![1]!["amount"] = "2.25", "totals", "figure on-hold USD 2.25 0 1.25 differs -1");
        yield return Total("a GL account", totals => totals["glBalances"]![0]!["amount"] = "122094.29", "trial-balance", "figure gl 1010-NZD debit 122094.29 0 122093.29 differs -1");
        yield return Total("the deposits", totals => totals["glBalances"]![2]!["amount"] = "122096.48", "trial-balance", "figure deposits NZD 122096.48 0 122095.48 differs -1");
        yield return Total("the debits", totals => totals["trialBalance"]![0]!["debits"] = "122096.95", "trial-balance", "figure debits NZD 122096.95 314.7 122410.65 differs -1");
        yield return Total("the credits", totals => totals["trialBalance"]![1]!["credits"] = "30586.25", "trial-balance", "figure credits USD 30586.25 0.15 30585.4 differs -1");
        yield return Total("interest not posted", totals => totals["interestNotPosted"]![0]!["amount"] = "317.23856789", "accrued-interest", "figure interest NZD 317.23856789 -1.53 314.70856789 differs -1");

        yield return Rule(1, "99-0001-0000061-004 NZD", ["counts"], "numbers accounts", "figure accounts 15 -4 10 differs -1", "figure accounts-by-currency NZD 9 -3 5 differs -1");
        yield return Rule(
            2, "99-0001-0000061-006 NZD 1.53 2026-11-26", ["counts", "accrued-interest"],
            "numbers accounts", "figure accounts 15 -4 10 differs -1", "figure accounts-by-currency NZD 9 -3 5 differs -1", "figure interest NZD 316.23856789 0 314.70856789 differs -1.53");
        yield return Rule(
            3, $"99-0001-0000061-007 {SmallPackage.LeftOutHeld} NZD 0.87", ["counts", "totals", "trial-balance"],
            "numbers accounts", "figure accounts 15 -4 10 differs -1", "figure accounts-by-currency NZD 9 -3 5 differs -1", "figure balances NZD 122095.49 -0.01 122094.61 differs -0.87",
            "figure left-out NZD 0 0 0.87 differs 0.87");
        yield return Rule(4, "99-0001-0000061-008 NZD", ["counts"], "numbers accounts", "figure accounts 15 -4 10 differs -1", "figure accounts-by-currency NZD 9 -3 5 differs -1");
        yield return Rule(5, $"{SmallPackage.Used} 3.65 4.38 SNZD SNZD-OLD", ["counts"], "figure accounts-in-use SNZD NZD 5 -4 0 differs -1", "figure accounts-in-use SNZD-OLD NZD 0 4 5 differs 1");
        yield return Rule(6, SmallPackage.FrozenForCredits, ["counts"], "figure blocks allActivity 1 0 2 differs 1", "figure blocks credits 1 0 0 differs -1");
        yield return Rule(7, $"{SmallPackage.Used} NZD 801.7 801.69 -0.01", ["totals"], "figure balances NZD 122095.49 -0.87 122094.61 differs -0.01");
        yield return Rule(8, $"{SmallPackage.LeftOutNone} none", ["counts"], "numbers customers", "figure customers 8 -1 6 differs -1");
        yield return Rule(10, $"{SmallPackage.WithoutTaxData} text", ["counts"], "figure tax-numbers 7 -1 5 differs -1");

        static (string, Action<WrittenPackage>, string[], string[]) Total(string name, Action<System.Text.Json.Nodes.JsonObject> change, string layer, string line) =>
            (name, package => package.Totals = change, [layer], [line]);

        // The control totals of a package that a test writes are worked out from what the rules name, so the line is taken out of the report alone, and what it holds off the
        // sum of its rule: a report whose sum is not that of its lines is no report (R6).
        static (string, Action<WrittenPackage>, string[], string[]) Rule(int rule, string named, string[] layers, params string[] lines) => ($"CR{rule}", package => package.Lines["cleansing.txt"] = report =>
        {
            Assert.That(report.Remove($"named CR{rule} {named}"), Is.True);
            var count = report.FindIndex(line => line.StartsWith($"rule CR{rule} ", StringComparison.Ordinal));
            report[count] = $"rule CR{rule} {int.Parse(report[count].Split(' ')[2], System.Globalization.CultureInfo.InvariantCulture) - 1}";
            var sum = report.FindIndex(line => line.StartsWith($"sum CR{rule} NZD ", StringComparison.Ordinal));
            if (sum >= 0)
            {
                report[sum] = $"sum CR{rule} NZD 0";
            }
        }, layers, lines);

        static void Raise(System.Text.Json.Nodes.JsonNode of, string count) => of[count] = (int)of[count]! + 1;
    }

    private static IEnumerable<TestCaseData> ChangesOfTheCore()
    {
        yield return Of(
            "an account that was credited",
            async (core, numbers) =>
            {
                var credited = await Use<AccountPostings>(core).Credit(
                    PostingReference.Of("later"), numbers(SmallPackage.RoundsDown), Money.Of(1m, Currency.FromCode("NZD")), GlAccountNumber.Of("1010-NZD"), null, null, Local, CancellationToken.None);
                Assert.That(credited, Is.InstanceOf<AccountPostingOutcome.Posted>());
            },
            ["totals", "records", "trial-balance"],
            "figure balances NZD 122095.49 -0.88 122095.61 differs 1",
            $"differs account {SmallPackage.RoundsDown} balance 250 251",
            "figure gl 1010-NZD debit 122093.29 0 122094.29 differs 1",
            "figure deposits NZD 122095.48 0 122096.48 differs 1",
            "figure debits NZD 122095.95 314.7 122411.65 differs 1",
            "figure credits NZD 122095.95 314.7 122411.65 differs 1");
        yield return Of(
            "a hold that was released",
            async (core, numbers) =>
            {
                var held = await Use<AccountHoldsReading>(core).Read(numbers(SmallPackage.OfACompany), CancellationToken.None);
                Assert.That(await Use<HoldReleasing>(core).Release(held!.Holds.Single().Id, StatedReason.Of("Later"), Local, CancellationToken.None), Is.InstanceOf<ReleaseHoldOutcome.Released>());
            },
            ["counts", "totals", "records"],
            "figure accounts-on-hold NZD 2 0 1 differs -1",
            "figure on-hold NZD 134.5 0 35.5 differs -99",
            $"differs account {SmallPackage.OfACompany} onHold 99 0",
            $"differs account {SmallPackage.OfACompany} holds");
        yield return Of(
            "an account freeze that was lifted",
            async (core, numbers) =>
            {
                var frozen = await Use<AccountReading>(core).Read(numbers(SmallPackage.FrozenForDebits), CancellationToken.None);
                Assert.That(await Use<AccountFreezeLifting>(core).Lift(frozen!.Freeze!.Id, StatedReason.Of("Later"), Local, CancellationToken.None), Is.InstanceOf<LiftAccountFreezeOutcome.Lifted>());
            },
            ["counts", "records"],
            "figure blocks debits 1 0 0 differs -1",
            $"differs account {SmallPackage.FrozenForDebits} freeze");
        yield return Of(
            "tax data that was set anew",
            async (core, _) =>
            {
                var held = new TaxData(new NewZealandTaxRule().Read("49091850"), TaxRate.Of(33m), Exempt: false);
                var change = new TaxDataChange(CustomerNumber.Of(SmallPackage.Person), CoreToLoad.LoadedOn, held);
                Assert.That(await Use<TaxDataSetting>(core).Set(TaxDataRequestId.Of("later"), change, Local, CancellationToken.None), Is.InstanceOf<SetTaxDataOutcome.Set>());
            },
            ["records"],
            $"differs customer {SmallPackage.Person} taxData");
        yield return Of(
            "a posting to GL accounts",
            async (core, _) =>
            {
                var one = Money.Of(1m, Currency.FromCode("USD"));
                PostingLine[] lines = [PostingLine.Of(GlAccountNumber.Of("5010-USD"), Side.Debit, one), PostingLine.Of(GlAccountNumber.Of("2030-USD"), Side.Credit, one)];
                await Use<GlPostings>(core).Post(PostingReference.Of("later"), lines, null, null, Local, CancellationToken.None);
            },
            ["trial-balance"],
            "figure gl 2030-USD credit 0 0 1 differs 1",
            "figure gl 5010-USD debit 0.25 0.15 1.4 differs 1",
            "figure debits USD 30585.25 0.15 30586.4 differs 1",
            "figure credits USD 30585.25 0.15 30586.4 differs 1");

        static TestCaseData Of(string name, Func<IServiceProvider, Func<string, AccountNumber>, Task> change, string[] layers, params string[] lines) =>
            new TestCaseData(change, layers, lines).SetArgDisplayNames(name);
    }

    /// <summary>R37: what became of the core after the load, one thing at a time.</summary>
    [TestCaseSource(nameof(ChangesOfTheCore))]
    public async Task What_changed_in_the_core_after_the_load_is_found_by_its_figures_and_its_record(object change, string[] layers, string[] lines)
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);
        await using (var core = CoreComposition.Compose(MigrationSettings.Read(Variables, NamedGlAccounts.Transit, out _)!, TextWriter.Null, TimeProvider.System))
        {
            await ((Func<IServiceProvider, Func<string, AccountNumber>, Task>)change)(core, number => NewZealandAccountNumberRule.OfTheNewCore.Read(number)!);
        }

        await Fails(layers, lines);
    }

    [Test]
    public async Task A_balance_row_that_the_ledger_does_not_say_makes_the_cores_own_comparison_differ()
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);
        WroteWrongRows = true;
        await Rows($"UPDATE b SET KeptBalance = KeptBalance + 1 FROM core.AccountBalance b JOIN core.Account a ON a.AccountId = b.AccountId WHERE a.AccountNumber = N'{SmallPackage.RoundsDown}'");

        Assert.That(await Reconcile(), Is.EqualTo(3), Error);

        Assert.That(OutputLines[^2..], Is.EqualTo(new[] { "core fails", "reconciliation fails" }));
        Assert.That((await File.ReadAllLinesAsync(Report))[^3..], Is.EqualTo(new[] { "core subledger differs 1", "core interest agrees 0", "result fails" }));
    }

    private static T Use<T>(IServiceProvider core)
        where T : class => ActivatorUtilities.GetServiceOrCreateInstance<T>(core);

    /// <summary>The reconciliation fails by these lines and by no other, in the layers that the test names. The core's own books agree.</summary>
    private async Task Fails(string[] layers, params string[] lines)
    {
        Assert.That(await Reconcile(), Is.EqualTo(3), Error);

        var report = await File.ReadAllLinesAsync(Report);
        var differing = report.Where(line => line.Contains(" differs ", StringComparison.Ordinal) || line.EndsWith(" differs", StringComparison.Ordinal) || line.StartsWith("differs ", StringComparison.Ordinal)).ToList();
        Assert.That(differing.Select(line => line.StartsWith("numbers ", StringComparison.Ordinal) ? string.Join(' ', line.Split(' ')[..2]) : line), Is.EqualTo(lines));
        Assert.That(OutputLines.Where(line => line.EndsWith(" fails", StringComparison.Ordinal)), Is.EqualTo(layers.Select(layer => $"layer {layer} fails").Append("reconciliation fails")));
        Assert.That(report.Count(line => line.StartsWith("layer ", StringComparison.Ordinal)), Is.EqualTo(5));
        Assert.That(report[^3..], Is.EqualTo(new[] { "core subledger agrees 0", "core interest agrees 0", "result fails" }));
    }

    private async Task IsRefused(string starts)
    {
        Assert.That(await Reconcile(), Is.EqualTo(1));
        Assert.That(ErrorLines[0], Does.StartWith(starts));
        Assert.That(Output, Is.Empty);
        Assert.That(File.Exists(Report), Is.False);
    }
}
