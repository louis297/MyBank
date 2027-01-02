using MyBank.FineractStandIn;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R10: a Fineract in which something happened after the date was closed is refused, and each thing is named.</summary>
public sealed class QuietTests : ExtractFixture
{
    private static readonly DateOnly Third = new(2026, 12, 3);

    [Test]
    public async Task The_small_bank_is_quiet()
    {
        Fill();

        await Extract();

        Assert.That(Error.ToString(), Does.Not.Contain("not quiet"));
    }

    [Test]
    public async Task A_deposit_dated_after_the_close_is_named_by_its_account_and_its_journal_entry_by_its_date()
    {
        Fill()[SmallBank.Used].Deposit(1m);
        Bank.RunJob();

        await IsNotQuiet($"a journal entry dated 2026-12-06", $"the account {SmallBank.Used}: a transaction dated 2026-12-06");
    }

    [Test]
    public async Task A_hold_dated_after_the_close_has_no_journal_entry_and_is_found_all_the_same()
    {
        Fill()[SmallBank.Used].Hold(1m);

        await IsNotQuiet($"the account {SmallBank.Used}: a transaction dated 2026-12-06");
        Assert.That(Error.ToString(), Does.Not.Contain("journal entry"));
    }

    [Test]
    public async Task A_deposit_that_was_booked_after_the_close_and_dated_before_it_is_found_by_the_date_of_its_booking()
    {
        Fill()[SmallBank.Used].Deposit(1m, Third);
        Bank.RunJob();

        await IsNotQuiet($"the account {SmallBank.Used}: a transaction dated 2026-12-03 that was booked on 2026-12-06");
    }

    [Test]
    public async Task A_back_dated_deposit_that_was_booked_before_the_close_is_quiet()
    {
        var bank = Fill();
        Bank.BusinessDate = SmallBank.Closed;
        bank[SmallBank.Used].Deposit(1m, Third);
        Bank.BusinessDate = SmallBank.Open;
        Bank.RunJob();

        await Extract();

        Assert.That(Error.ToString(), Does.Not.Contain("not quiet"));
    }

    /// <summary>An undo marks the transaction in place, and no field of it says when (LG6 R33). Its journal entries do (LG6 R34).</summary>
    [Test]
    public async Task A_deposit_that_was_undone_after_the_close_is_found_by_the_journal_entry_that_was_made_last()
    {
        Undo(DepositOfTheThird(), on: SmallBank.Open);

        await IsNotQuiet("a journal entry dated 2026-12-03 that was made on 2026-12-06");
        Assert.That(Error.ToString(), Does.Not.Contain(SmallBank.Used), "nothing of the account shows it");
    }

    [Test]
    public async Task A_deposit_that_was_undone_before_the_close_is_quiet()
    {
        Undo(DepositOfTheThird(), on: SmallBank.Closed);

        Assert.That(await Extract(), Is.Zero, Error.ToString());
    }

    [Test]
    public async Task A_customer_with_a_later_date_in_its_timeline_is_named()
    {
        Fill().Other.ActivatedOn = SmallBank.Open;

        await IsNotQuiet("the customer C000003: activatedOnDate 2026-12-06");
    }

    [Test]
    public async Task An_account_with_a_later_date_in_its_timeline_is_named()
    {
        Fill()[SmallBank.Applied].ApprovedOn = SmallBank.Open;

        await IsNotQuiet($"the account {SmallBank.Applied}: approvedOnDate 2026-12-06");
    }

    [Test]
    public async Task Everything_that_is_found_is_named()
    {
        var bank = Fill();
        bank.Other.ActivatedOn = SmallBank.Open;
        bank[SmallBank.Used].Hold(1m);
        bank[SmallBank.Unused].Deposit(1m, Third);

        await IsNotQuiet("C000003", SmallBank.Used, SmallBank.Unused);
    }

    private (StandInAccount Account, long Deposit) DepositOfTheThird()
    {
        var account = Fill()[SmallBank.Used];
        Bank.BusinessDate = Third;
        return (account, account.Deposit(1m));
    }

    private void Undo((StandInAccount Account, long Deposit) its, DateOnly on)
    {
        Bank.BusinessDate = on;
        its.Account.Undo(its.Deposit);
        Bank.BusinessDate = SmallBank.Open;
        Bank.RunJob();
    }

    private async Task IsNotQuiet(params string[] named)
    {
        Assert.That(await Extract(), Is.EqualTo(1));
        Assert.That(Error.ToString(), Does.Contain("not quiet").And.Contain("2026-12-05").And.Contain("before anything is booked on 2026-12-06"));
        foreach (var text in named)
        {
            Assert.That(Error.ToString(), Does.Contain(text));
        }

        Assert.That(Output.ToString(), Is.Empty);
        AssertNoFile();
    }
}
