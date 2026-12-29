using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Openings;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE5 R5: what is a use of an account, and the business date since which it is unused, on a core whose first business date is 2026-11-01.</summary>
public sealed class UnusedSinceTests : ProofFixture
{
    /// <summary>After each test the comparison of the subledger with the GL agrees: the date by the balance row is the date by the records (PE5 R8).</summary>
    [TearDown]
    public async Task TheComparisonAgrees() => Assert.That((await Compare()).Agrees, Is.True);

    [Test]
    public async Task A_new_account_is_unused_since_its_opening_date()
    {
        await InNovember();
        await OnDate(November(2));

        Assert.That(await UnusedSince(await NewAccount()), Is.EqualTo(November(2)));
    }

    [Test]
    public async Task A_credit_a_debit_and_a_transfer_are_each_a_use_of_every_account_that_they_name()
    {
        await InNovember();
        var (cash, account, second) = (await Cash(), await NewAccount(), await NewAccount());

        await OnDate(November(5));
        await Posted(Credit(account, NzdOf(100m), cash));
        Assert.That(await UnusedSince(account), Is.EqualTo(November(5)), "the credit");

        await OnDate(November(6));
        await Posted(Debit(account, NzdOf(10m), cash));
        Assert.That(await UnusedSince(account), Is.EqualTo(November(6)), "the debit");
        Assert.That(await UnusedSince(second), Is.EqualTo(November(1)), "nobody has used it yet");

        await OnDate(November(7));
        await Posted(Transfer(account, second, NzdOf(10m)));
        Assert.That((await UnusedSince(account), await UnusedSince(second)), Is.EqualTo((November(7), November(7))), "the transfer");
    }

    [Test]
    public async Task The_date_of_a_use_is_its_booking_date_whatever_its_value_date()
    {
        await InNovember();
        var (cash, account) = (await Cash(), await NewAccount());
        await OnDate(November(10));

        await Posted(Credit(account, NzdOf(100m), cash, valueDate: November(3)));

        Assert.That(await UnusedSince(account), Is.EqualTo(November(10)));
    }

    [Test]
    public async Task What_no_customer_did_and_what_was_not_posted_is_no_use()
    {
        await InNovember();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());
        await Posted(Credit(account, NzdOf(100m), cash));
        await OnDate(November(2));
        var credit = await Posted(Credit(account, NzdOf(50m), cash, reference));
        await OnDate(November(3));

        await MovesNoDate("a hold and its release", async () => await Released(ReleaseHold(await Placed(PlaceHold(account, NzdOf(10m))))));
        await MovesNoDate("an account freeze and its lifting", async () => await Lifted(LiftFreeze(await Placed(PlaceFreeze(account)))));
        await MovesNoDate(
            "a debit that is refused",
            async () => Assert.That(await Debit(account, NzdOf(500m), cash), Is.EqualTo(Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(150m))))));
        await MovesNoDate("a credit that was posted before", async () => Assert.That(await Credit(account, NzdOf(50m), cash, reference), Is.EqualTo(Again(credit))));
        await MovesNoDate("a GL posting", async () => await GlPosting(cash, await Cash(), NzdOf(1m)));
        await MovesNoDate("the reads", async () => Assert.That((await ReadAccount(account))?.Balance, Is.EqualTo(await BalanceRow(account))));
        await MovesNoDate("a reversal of a use", async () => await Posted(Reverse(credit.Id)));
        await MovesNoDate("a change to dormant", async () => await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant)));

        async Task MovesNoDate(string what, Func<Task> done)
        {
            await done();
            Assert.That(await UnusedSince(account), Is.EqualTo(November(2)), what);
        }
    }

    [Test]
    public async Task An_interest_payment_and_its_tax_are_no_use()
    {
        await InNovember();
        var account = await Account(new AccountContent(await Customer(), await Savings()));
        await Posted(Credit(account, NzdOf(100_000m), await Cash()));

        await OnDate(BusinessDate.Of(2026, 12, 2));

        var row = (await BalanceRow(account))!;
        Assert.That(row.LastLineNumber, Is.EqualTo(3), "the credit, the interest payment and the withholding");
        Assert.That(row.Kept, Is.GreaterThan(NzdOf(100_000m)));
        Assert.That(row.UnusedSince, Is.EqualTo(November(1)));
    }

    [Test]
    public async Task An_account_that_is_made_open_again_is_unused_since_that_date()
    {
        await InNovember();
        var account = await AccountWith(NzdOf(100m));
        await OnDate(November(3));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));
        Assert.That(await UnusedSince(account), Is.EqualTo(November(1)));
        await OnDate(November(9));

        await Changed(AccountState.Dormant, AccountState.Open, ChangeState(account, AccountState.Open));

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(100m), 1, November(9))));
    }

    [Test]
    public async Task A_credit_of_a_dormant_account_is_a_use_and_leaves_it_dormant()
    {
        await InNovember();
        var account = await AccountWith(NzdOf(100m));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));
        await OnDate(November(12));

        await Posted(Credit(account, NzdOf(50m), await Cash()));

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(150m), 2, November(12)).InState(AccountState.Dormant, November(12))));
    }

    /// <summary>No use case leaves an account so: the test writes the date past the code, as a row that was loaded may hold it.</summary>
    [Test]
    public async Task An_account_that_is_unused_since_a_later_date_is_refused_what_would_move_the_date_back()
    {
        await InNovember();
        var (cash, account, other, reference) = (await Cash(), await NewAccount(), await AccountWith(NzdOf(100m)), NewReference());
        var credit = await Posted(Credit(account, NzdOf(100m), cash, reference));
        await WriteBalance(account, "UnusedSince = '2026-11-03'");
        var before = await BalanceRow(account);

        await IsRefused("a credit", () => Credit(account, NzdOf(1m), cash));
        await IsRefused("a debit", () => Debit(account, NzdOf(1m), cash));
        await IsRefused("a transfer from it", () => Transfer(account, other, NzdOf(1m)));
        await IsRefused("a transfer to it", () => Transfer(other, account, NzdOf(1m)));
        Assert.That(await Debit(account, NzdOf(101m), cash), Is.EqualTo(Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(100m)))), "every other reason comes first");
        Assert.That(await Credit(account, NzdOf(100m), cash, reference), Is.EqualTo(Again(credit)));
        Assert.That((await BalanceRow(account), (await BalanceRow(other))!.Kept), Is.EqualTo((before, NzdOf(100m))), "nothing was written");

        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));
        ChangeAccountStateOutcome? opened = null;
        await Assert.ThatAsync(async () => opened = await ChangeState(account, AccountState.Open), Throws.Nothing);
        Assert.That(opened, Is.EqualTo(NoChange(new RestraintRefusal.UnusedSinceLaterDate(account, November(3)))));

        await Posted(Reverse(credit.Id));
        await OnDate(November(3));
        await Changed(AccountState.Dormant, AccountState.Open, ChangeState(account, AccountState.Open));
        await Posted(Credit(account, NzdOf(1m), cash));
        WroteWrongRows = false;

        async Task IsRefused(string what, Func<Task<AccountPostingOutcome>> ask)
        {
            AccountPostingOutcome? outcome = null;
            await Assert.ThatAsync(async () => outcome = await ask(), Throws.Nothing, what);
            Assert.That(outcome, Is.EqualTo(Refused(new AccountPostingRefusal.UnusedSinceLaterDate(account, November(3)))), what);
        }
    }

    [Test]
    public async Task Of_a_credit_and_a_debit_at_once_each_is_posted_and_the_date_is_that_of_both()
    {
        await InNovember();
        var (cash, account) = (await Cash(), await AccountWith(NzdOf(100m)));
        await OnDate(November(4));

        var both = await AtOnce(account, () => Credit(account, NzdOf(30m), cash, lockTimeout: Patient), () => Debit(account, NzdOf(20m), cash, lockTimeout: Patient));

        Assert.That(both, Has.All.InstanceOf<AccountPostingOutcome.Posted>());
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(110m), 3, November(4))));
    }

    private async Task<BusinessDate?> UnusedSince(AccountNumber account) => (await BalanceRow(account))?.UnusedSince;
}
