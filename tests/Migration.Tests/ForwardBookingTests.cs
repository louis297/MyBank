using System.Globalization;
using MyBank.Migration.Domain;
using MyBank.Migration.Forwarding;
using MyBank.Migration.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>MG8 R16, R17 and R19: what <c>forward</c> needs to find, and how it books the plan of the core's business date, which is 2026-12-31 here.</summary>
public sealed class ForwardBookingTests : ForwardFixture
{
    private const string NotTakenOn = "99-0001-0000061-004";

    /// <summary>The line that says how a date was booked.</summary>
    private string Booked => OutputLines.Single(line => line.StartsWith("booked 2026-12-31 ", StringComparison.Ordinal));

    /// <summary>The verb exits with 1, says one line for each text, and wrote nothing into the core.</summary>
    private async Task IsRefused(params string[] named)
    {
        var before = await Books.Of(Database.Core);

        Assert.That(await Forward(), Is.EqualTo(1));

        Assert.That(ErrorLines, Has.Length.EqualTo(named.Length), Error);
        foreach (var (line, text) in ErrorLines.Zip(named))
        {
            Assert.That(line, Does.Contain(text));
        }

        Assert.That(await Books.Of(Database.Core), Is.EqualTo(before));
    }

    // ---- R17: each step ----

    [Test]
    public async Task Each_step_of_the_plan_is_carried_out_in_the_name_of_the_run_under_its_generator_reference()
    {
        await TakeOn();
        Plan(
            First,
            "open-customer C000389 person Hana Ngata",
            $"deposit {SmallPackage.Used} 10.00 NZD",
            $"withdrawal {SmallPackage.Dollars} 25.50 USD",
            $"hold {SmallPackage.Used} 3.00 NZD",
            $"deposit {NotTakenOn} 99.00 NZD",
            $"release {SmallPackage.Used} GEN-20261231-00004",
            $"undo {SmallPackage.Used} GEN-20261231-00002",
            $"close {SmallPackage.Empty}",
            $"block {SmallPackage.OfTheExempt} credits",
            "tax-number C000389 19615847");

        Assert.That(await Forward(), Is.Zero, Error);

        Assert.That(await Postings(), Is.EqualTo(new[]
        {
            $"GEN-20261231-00002 2026-12-31 2026-12-31 parallel-run debit 1010-NZD 10.00 credit {SmallPackage.Used} 10.00",
            $"GEN-20261231-00003 2026-12-31 2026-12-31 parallel-run debit {SmallPackage.Dollars} 25.50 credit 1010-USD 25.50",
            $"GEN-20261231-00007 2026-12-31 2026-12-31 parallel-run credit 1010-NZD 10.00 debit {SmallPackage.Used} 10.00",
        }));
        Assert.That(await Holds(), Is.EqualTo(new[]
        {
            $"{SmallPackage.Used} 3.00 Parallel run: GEN-20261231-00004 by parallel-run on 2026-12-31, released: Parallel run: GEN-20261231-00006 by parallel-run on 2026-12-31",
        }));
        Assert.That(
            await Rows("SELECT CONCAT(a.AccountNumber, ' ', c.ToState, ' ', c.Reason COLLATE Latin1_General_100_BIN2, ' ', c.ChangedBy, ' ', c.RequestId) FROM core.AccountStateChange c JOIN core.Account a ON a.AccountId = c.AccountId WHERE c.ToState = N'closed'"),
            Is.EqualTo(new[] { $"{SmallPackage.Empty} closed Parallel run: GEN-20261231-00008 parallel-run GEN-20261231-00008" }));
        Assert.That(
            await Rows("SELECT CONCAT(a.AccountNumber, ' ', f.Blocks, ' ', f.Reason COLLATE Latin1_General_100_BIN2, ' ', f.RequestId) FROM core.AccountFreeze f JOIN core.Account a ON a.AccountId = f.AccountId WHERE f.PlacedBy = N'parallel-run'"),
            Is.EqualTo(new[] { $"{SmallPackage.OfTheExempt} allActivity Parallel run: GEN-20261231-00009 GEN-20261231-00009" }));
        Assert.That(Booked, Is.EqualTo("booked 2026-12-31 7 0 3"));
        Assert.That(
            OutputLines.Take(3),
            Is.EqualTo(new[] { $"package {WrittenPackage.NameOf(Folder)}", "dates 2026-12-31 2027-01-02", "business-date 2026-12-31" }));
    }

    [Test]
    public async Task The_plan_of_no_other_date_is_booked()
    {
        await TakeOn();
        Plan(First, $"deposit {SmallPackage.Used} 10.00 NZD");
        Plan(NewYear, $"deposit {SmallPackage.Used} 20.00 NZD");
        var asked = new List<string>();
        Around(core => new CoreOfATest(core, (_, step) =>
        {
            asked.Add($"{step.Step.BookedOn}");
            return null;
        }));

        await Forward();

        Assert.That(asked, Is.Not.Empty);
        Assert.That(asked[0], Is.EqualTo("2026-12-31"));
        Assert.That((await Postings()).Where(line => line.Contains(" 2026-12-31 ", StringComparison.Ordinal)), Has.Exactly(1).Items);
    }

    /// <summary>MG2 R27: the stated reason of a hold that was taken on ends with the generator reference of the legacy bank's hold.</summary>
    [Test]
    public async Task A_hold_that_was_taken_on_is_released_by_its_reference_and_a_second_start_asks_nothing_for_it()
    {
        await TakeOn(package => package.Account(SmallPackage.Used)["holds"]![1]!["statedReason"] = "Taken on: hold of 2026-12-04, reference GEN-20261204-00012");
        Plan(First, $"release {SmallPackage.Used} GEN-20261204-00012", $"release {SmallPackage.Used} GEN-20261204-00001");

        Assert.That(await Forward(), Is.Zero, Error);

        string[] released = [$"{SmallPackage.Used} 10.50 Taken on: hold of 2026-12-04, reference GEN-20261204-00012 by migration-load on 2026-12-31, released: Parallel run: GEN-20261231-00001 by parallel-run on 2026-12-31"];
        Assert.That(await Holds(), Is.EqualTo(released), "no hold in place names the other reference, and nothing is asked for it");
        Assert.That(Booked, Is.EqualTo("booked 2026-12-31 1 1 0"));
    }

    /// <summary>The account has earned 0.30, and its customer is exempt: 42.42 and 0.30 are paid out.</summary>
    [Test]
    public async Task A_close_paid_pays_the_interest_off_the_cycle_debits_the_whole_balance_and_closes_the_account()
    {
        await TakeOn();
        Plan(First, $"close-paid {SmallPackage.OfTheExempt}", $"deposit {SmallPackage.OfTheExempt} 1.00 NZD");

        Assert.That(await Forward(), Is.Zero, Error);

        Assert.That(await Held(SmallPackage.OfTheExempt), Is.EqualTo("closed 0.00 0.00"));
        Assert.That(await Postings(), Is.EqualTo(new[] { $"GEN-20261231-00001 2026-12-31 2026-12-31 parallel-run debit {SmallPackage.OfTheExempt} 42.72 credit 1010-NZD 42.72" }));
        Assert.That(
            await Rows("SELECT CONCAT(CONVERT(decimal(19,2), p.Amount), ' ', p.OffCycle, ' ', p.PaidBy) FROM core.InterestPayment p"),
            Is.EqualTo(new[] { "0.30 1 parallel-run" }));
        Assert.That(Booked, Is.EqualTo("booked 2026-12-31 1 0 1"), "the account has left the run");
    }

    [Test]
    public async Task A_close_paid_of_an_account_that_holds_nothing_debits_nothing()
    {
        await TakeOn();
        Plan(First, $"close-paid {SmallPackage.Empty}");

        Assert.That(await Forward(), Is.Zero, Error);

        Assert.That(await Held(SmallPackage.Empty), Is.EqualTo("closed 0.00 0.00"));
        Assert.That(await Postings(), Is.Empty);
    }

    // ---- R19: a second start, a refusal, and "try again later" ----

    [Test]
    public async Task A_run_that_is_stopped_after_the_second_step_goes_on_and_the_date_holds_each_step_once()
    {
        await TakeOn();
        Plan(
            First,
            $"deposit {SmallPackage.Used} 10.00 NZD",
            $"hold {SmallPackage.Used} 3.00 NZD",
            $"withdrawal {SmallPackage.Used} 4.00 NZD",
            $"block {SmallPackage.RoundsDown} debits",
            $"close-paid {SmallPackage.OfTheExempt}",
            $"close {SmallPackage.Empty}");
        Around(core => new CoreOfATest(core, (number, _) => number == 3 ? throw new KilledException() : null));
        Assert.That(await Forward(), Is.EqualTo(1));
        Forwarding = ForwardSetup.Usual;

        Assert.That(await Forward(), Is.Zero, Error);

        Assert.That(Booked, Is.EqualTo("booked 2026-12-31 4 2 0"));
        Assert.That(await Postings(), Has.Count.EqualTo(3));
        Assert.That(await Held(SmallPackage.Used), Is.EqualTo("open 807.69 38.50"));
        var books = await Books.Of(Database.Core);

        Assert.That(await Forward(), Is.Zero, Error);

        Assert.That(Booked, Is.EqualTo("booked 2026-12-31 0 6 0"));
        Assert.That(await Books.Of(Database.Core), Is.EqualTo(books));
    }

    [Test]
    public async Task A_refusal_stops_the_run_names_the_step_and_asks_for_no_other()
    {
        await TakeOn();
        Plan(First, $"deposit {SmallPackage.Used} 10.00 NZD", $"withdrawal {SmallPackage.Used} 900.00 NZD", $"deposit {SmallPackage.Used} 20.00 NZD");

        Assert.That(await Forward(), Is.EqualTo(1));

        Assert.That(ErrorLines, Has.Length.EqualTo(1), Error);
        Assert.That(Error, Does.Contain("GEN-20261231-00002").And.Contain("insufficientFunds"));
        Assert.That((await Postings()).Select(line => line.Split(' ')[0]), Is.EqualTo(new[] { "GEN-20261231-00001" }));
    }

    [Test]
    public async Task Each_use_case_of_the_core_may_refuse()
    {
        await TakeOn();
        foreach (var (step, word) in new[]
        {
            ($"deposit {SmallPackage.Frozen} 1.00 USD", "accountFrozen"),
            ($"hold {SmallPackage.Used} 900.00 NZD", "insufficientFunds"),
            ($"block {SmallPackage.Frozen} all", "alreadyFrozen"),
            ($"close {SmallPackage.RoundsDown}", "balanceNotZero"),
            ($"deposit {SmallPackage.Dollars} 1.00 NZD", "wrongCurrency"),
        })
        {
            Plan(First, step);

            Assert.That(await Forward(), Is.EqualTo(1), step);

            Assert.That(ErrorLines, Has.Length.EqualTo(1), step);
            Assert.That(Error, Does.Contain("GEN-20261231-00001").And.Contain(word), step);
        }
    }

    [TestCase(10, 0)]
    [TestCase(11, 1)]
    public async Task Try_again_later_is_asked_again_after_a_second_ten_times_at_most(int answers, int exit)
    {
        await TakeOn();
        Plan(First, $"deposit {SmallPackage.Used} 10.00 NZD");
        var pauses = new List<TimeSpan>();
        Around(core => new CoreOfATest(core, (number, _) => number <= answers ? new AnswerToAStep.TryAgainLater() : null), pauses.Add);

        Assert.That(await Forward(), Is.EqualTo(exit), Error);

        Assert.That(pauses.Count(pause => pause == TimeSpan.FromSeconds(1)), Is.EqualTo(10));
        if (exit == 1)
        {
            Assert.That(Error, Does.Contain("GEN-20261231-00001").And.Contain("taking no business"));
        }
    }

    // ---- R16: what it needs ----

    [Test]
    public async Task A_batch_that_was_never_begun_is_refused()
    {
        await Make(new CoreToLoad { First = First });
        SmallPackage.Write(AsAt).Write(Folder);

        await IsRefused("batch 1: it was never begun");
    }

    [Test]
    public async Task Another_package_than_the_one_that_was_loaded_is_refused()
    {
        await TakeOn();
        Directory.Delete(Folder, recursive: true);
        var other = SmallPackage.Write(AsAt);
        other.Customer(SmallPackage.Person)["name"] = "Another Name";
        other.Write(Folder);

        await IsRefused("another package");
    }

    [Test]
    public async Task A_core_whose_business_date_is_past_the_run_is_refused()
    {
        await TakeOn();
        await Database.MoveTheBusinessDateOn(4);

        await IsRefused("business-date: that of the core is 2027-01-04");
    }

    [Test]
    public async Task A_settlement_account_that_is_not_named_or_cannot_be_one_is_refused_and_every_lack_is_said()
    {
        await TakeOn();
        Variables.Remove("Migration__SettlementAccounts__USD");
        Variables["Migration__SettlementAccounts__NZD"] = "2010-NZD";

        await IsRefused("gl-account 2010-NZD", "Migration__SettlementAccounts__USD");

        Variables["Migration__SettlementAccounts__NZD"] = "1010-USD";
        Variables["Migration__SettlementAccounts__USD"] = "1099-USD";

        await IsRefused("gl-account 1010-USD", "gl-account 1099-USD");
    }

    [Test]
    public async Task Plans_that_are_refused_are_said_so_before_anything_is_written()
    {
        await TakeOn();
        File.Delete(Path.Combine(Plans, "2027-01-01.txt"));

        await IsRefused("The plans are refused. 2027-01-01.txt");
    }

    private static IEnumerable<TestCaseData> WrongSettings()
    {
        yield return Of("no settlement account", "Migration__SettlementAccounts__", variables => { variables.Remove("Migration__SettlementAccounts__NZD"); variables.Remove("Migration__SettlementAccounts__USD"); });
        yield return Of("a settlement account that is none", "Migration__SettlementAccounts__NZD", variables => variables["Migration__SettlementAccounts__NZD"] = "1010 nzd");
        yield return Of("no time zone", "Bank__TimeZone", variables => variables.Remove("Bank__TimeZone"));
        yield return Of("the owner", "ConnectionStrings__Owner", variables => variables["ConnectionStrings__Owner"] = "x");

        static TestCaseData Of(string name, string variable, Action<Dictionary<string, string?>> change) => new TestCaseData(change, variable).SetArgDisplayNames(name);
    }

    [TestCaseSource(nameof(WrongSettings))]
    public async Task A_wrong_setting_exits_with_2_and_a_transit_account_is_no_setting_of_it(Action<Dictionary<string, string?>> change, string variable)
    {
        Variables["ConnectionStrings__Core"] = "Server=tcp:nowhere.invalid,1433;Database=MyBank;User ID=mybank_core;Password=NotARealPassword1";
        Variables["Migration__TransitAccounts__NZD"] = "no number";
        change(Variables);

        Assert.That(await Forward(), Is.EqualTo(2), Error);

        Assert.That(ErrorLines, Has.Length.EqualTo(1).And.All.StartsWith(variable));
        Assert.That(Error, Does.Not.Contain("1010 nzd"));
    }

    [Test]
    public async Task No_output_holds_a_name_or_a_tax_number()
    {
        await TakeOn();
        Plan(First, "open-customer C000389 person Hana Ngata", $"withdrawal {SmallPackage.Used} 900.00 NZD", "tax-number C000389 19615847");

        await Forward();

        foreach (var held in new[] { "Hana", "Ngata", "19615847", "David", "White", "49091850" })
        {
            Assert.That(Output + Error, Does.Not.Contain(held));
        }
    }
}
