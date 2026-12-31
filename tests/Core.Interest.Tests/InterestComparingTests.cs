using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Comparisons;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Testing;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R30, PE6 R24 and MG3 R29: the comparison of what the GL owes as interest with what the accounts have accrued.</summary>
public sealed class InterestComparingTests : InterestFixture
{
    [Test]
    public async Task It_agrees_after_a_month_and_its_payment()
    {
        await Start(Day(28));
        var account = await AccountThatHolds(1940.71m);
        await AccountThatHolds(2000m);
        await CloseUpTo(Day(31));

        await Agrees(1.18m);

        await CloseUpTo(Day(32));
        Assert.That(await PaymentsOf(account), Has.Count.EqualTo(1));
        await Agrees(0.39m);
    }

    /// <summary>MG3 R22 and R29: what an account was taken on with counts as an accrual of the day before its first, until it is paid.</summary>
    [Test]
    public async Task It_agrees_on_an_account_that_was_taken_on_from_the_first_moment_and_after_its_first_payment()
    {
        await Start(Day(2));
        var account = await AccountTakenOn(1000m, 13.164m);
        await AccountTakenOn(0m, 0m);
        await AccountTakenOn(1000m, 0m, await ProductThatPaysNone());

        await Agrees(13.16m);

        await CloseUpTo(Day(3));
        Assert.That(await AccruedOf(account), Is.EqualTo("13.26400000"));
        await Agrees(13.26m);

        await PayOffCycle(account);
        await Agrees(0m);
        await CloseUpTo(Day(4));
        await Agrees(0.10m);
    }

    [Test]
    public async Task An_account_that_was_taken_on_differs_when_its_accrued_interest_is_not_what_it_brought()
    {
        await Start();
        WroteWrongInterest = true;
        var account = await AccountTakenOn(1000m, 13.16m);
        await AccountTakenOn(1000m, 7m);

        // It still rounds to what it did, so the GL account agrees.
        await AsTheOwner("UPDATE core.AccruedInterest SET Amount = 13.1601 WHERE Amount = 13.16");

        var comparison = await Compare();
        Assert.That(comparison.DifferingAccountNumbers, Is.EqualTo(new[] { account }));
        Assert.That(comparison.GlAccounts.Single().Agrees, Is.True);
    }

    [Test]
    public async Task Each_interest_payable_is_compared_with_the_accounts_whose_products_name_it()
    {
        await Start();
        var other = await Database.OpenInterestGlAccounts(Nzd, Clock);
        await AccountThatHolds(1000m);
        await AccountThatHolds(3000m, await Product(Rate(3.65m)));
        await AccountThatHolds(5000m, await Product(Rate(3.65m), other));
        await CloseUpTo(Day(2));

        var comparison = await Compare();

        var expected = new[] { new GlAccountInterest(Pair.Payable, NzdOf(0.40m), NzdOf(0.40m)), new GlAccountInterest(other.Payable, NzdOf(0.50m), NzdOf(0.50m)) };
        Assert.That(comparison.GlAccounts, Is.EqualTo(expected.OrderBy(its => its.GlAccount.Value, StringComparer.Ordinal)));
        Assert.That(comparison.Agrees, Is.True);
    }

    [Test]
    public async Task It_agrees_at_every_moment_of_the_two_steps()
    {
        await Start(Day(30));
        await FiveAccounts();
        await CloseUpTo(Day(31));
        await StartTheClose(Day(31));

        // Two of the five accounts are paid, and then two have the accrual of the date.
        await Paying(2, new AfterPages<Paying>(1, () => Agrees(0.30m))).Pay(Day(31), CancellationToken.None, CancellationToken.None);
        await Agrees(0m);
        await Accruing(2, new AfterPages<Accruing>(1, () => Agrees(0.20m))).Accrue(Day(31), CancellationToken.None, CancellationToken.None);
        await Agrees(0.50m);
    }

    /// <summary>Two of the five accounts are adjusted, then four, and then all. Each has accrued 0.30 by then, and its interest adjustment is 0.10.</summary>
    [Test]
    public async Task It_agrees_at_every_moment_of_the_interest_adjustments()
    {
        await Start();
        var accounts = await FiveAccounts();
        await CloseUpTo(Day(2));
        foreach (var account in accounts)
        {
            await Credit(account, 1000m, valueDate: First);
        }

        await CloseAsFarAsTheAdjustments(Day(2));
        await Agrees(1.50m);

        await Adjusting(2, new AfterPages<Adjusting>(1, () => Agrees(1.70m))).Adjust(Day(2), CancellationToken.None, CancellationToken.None);

        await Agrees(2.00m);
    }

    /// <summary>The account was paid 3.00 for November, and earned none of it: its accrued interest is -2.99910000.</summary>
    [Test]
    public async Task It_agrees_with_an_interest_payable_below_zero()
    {
        await Start();
        var credit = await Credit(await AccountThatHolds(0m), 1000m);
        await CloseUpTo(Day(33));
        await Reverse(credit);
        await CloseAsFarAsTheAdjustments(Day(33));

        await Adjust(Day(33));

        await Agrees(-3.00m);
    }

    [Test]
    public async Task It_finds_an_account_whose_interest_adjustment_did_not_move_its_accrued_interest()
    {
        await Start();
        WroteWrongInterest = true;
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(2));
        await Credit(account, 20m, valueDate: First);
        await CloseAsFarAsTheAdjustments(Day(2));
        await Adjust(Day(2));

        // It still rounds to what it did, so the GL account agrees.
        await AsTheOwner("UPDATE core.AccruedInterest SET Amount = Amount - 0.002");

        var comparison = await Compare();
        Assert.That(comparison.DifferingAccountNumbers, Is.EqualTo(new[] { account }));
        Assert.That(comparison.GlAccounts.Single().Agrees, Is.True);
    }

    [Test]
    public async Task It_finds_a_GL_account_that_was_posted_to_beside_the_interest()
    {
        await Start();
        await AccountThatHolds(1000m);
        await CloseUpTo(Day(2));
        WroteWrongInterest = true;

        await PostToTheGl(Cash, Pair.Payable, 7m);

        var comparison = await Compare();
        var differs = comparison.GlAccounts.Single();
        Assert.That((differs.GlBalance, differs.AccruedInterest, differs.Difference, differs.Agrees), Is.EqualTo((NzdOf(7.10m), NzdOf(0.10m), NzdOf(7m), false)));
        Assert.That((comparison.Agrees, comparison.DifferingAccounts), Is.EqualTo((false, 0)));
    }

    [Test]
    public async Task It_finds_an_account_whose_accrued_interest_is_not_the_sum_of_its_accruals()
    {
        await Start();
        WroteWrongInterest = true;
        var (account, _, small) = (await AccountThatHolds(1000m), await AccountThatHolds(1000m), await AccountThatHolds(5m));
        await CloseUpTo(Day(2));

        // The first still rounds to what it did, and the last, which rounds to zero, has no interest row any more. So the GL account agrees.
        await AsTheOwner($"UPDATE core.AccruedInterest SET Amount = Amount + 0.001 WHERE AccountId = {await IdOf(account)}");
        await AsTheOwner($"DELETE FROM core.AccruedInterest WHERE AccountId = {await IdOf(small)}");

        var comparison = await Compare();
        Assert.That((comparison.DifferingAccounts, comparison.Agrees), Is.EqualTo((2, false)));
        Assert.That(comparison.DifferingAccountNumbers, Is.EqualTo(new[] { account, small }));
        Assert.That(comparison.GlAccounts.Single().Agrees, Is.True);
    }

    [Test]
    public async Task What_is_left_on_a_closed_account_is_not_looked_at()
    {
        await Start();
        WroteWrongInterest = true;
        var account = await AccountThatHolds(40m);
        await CloseUpTo(Day(2));
        await Debit(account, 40m);
        await ChangeState(account, AccountState.Closed);

        await AsTheOwner("UPDATE core.AccruedInterest SET Amount = 0.001");

        Assert.That((await Compare()).Agrees, Is.True);
    }

    [Test]
    public async Task It_names_a_hundred_accounts_and_counts_them_all()
    {
        await Start();
        WroteWrongInterest = true;
        var accounts = new List<AccountNumber>();
        for (var at = 0; at < 101; at++)
        {
            accounts.Add(await AccountThatHolds(0m));
        }

        await CloseUpTo(Day(2));
        await AsTheOwner("UPDATE core.AccruedInterest SET Amount = 0.004");

        var comparison = await Compare();
        Assert.That(comparison.DifferingAccounts, Is.EqualTo(101));
        Assert.That(comparison.DifferingAccountNumbers, Is.EqualTo(accounts.Take(100)));
    }

    [Test]
    public async Task With_no_product_that_names_an_interest_payable_it_has_no_GL_account_and_agrees()
    {
        await using var database = await TestRun.FreshDatabase(first: new FirstBusinessDate(First, CalendarMode.FastForward, Clock), currencies: [Nzd]);

        var comparison = await Comparing(database).Compare(CancellationToken.None);

        Assert.That((comparison.GlAccounts.Count, comparison.DifferingAccounts, comparison.Agrees), Is.EqualTo((0, 0, true)));
    }

    /// <summary>Holds that the comparison agrees, and that both sides of the interest payable of the test are this.</summary>
    private async Task Agrees(decimal amount)
    {
        var comparison = await Compare();

        Assert.That(comparison.GlAccounts, Is.EqualTo(new[] { new GlAccountInterest(Pair.Payable, NzdOf(amount), NzdOf(amount)) }));
        Assert.That((comparison.DifferingAccounts, comparison.DifferingAccountNumbers.Count, comparison.Agrees), Is.EqualTo((0, 0, true)));
    }
}
