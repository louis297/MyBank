using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL4 R7: the sums of an account up to a value date. The accounts are of the test's own making.</summary>
public sealed class AccountSumsTests : PostingFixture
{
    private static readonly AccountId Account = AccountId.Of(7001);

    private AccountSumsReading Sums(TimeSpan? lockTimeout = null) =>
        new(LedgerStore.Contexts(Database.Core, lockTimeout), new(LedgerStore.Contexts(Database.Core, lockTimeout), Calendar, Clock));

    private Task<AccountSumsAnswer> Stand(BusinessDate valueDate, AccountId? account = null, Currency? currency = null) =>
        Sums().AsTheBooksStand(account ?? Account, currency ?? Nzd, valueDate, CancellationToken.None);

    private Task<AccountSumsAnswer> Stood(BusinessDate date, BusinessDate valueDate) => Sums().AtTheCloseOf(date, Account, Nzd, valueDate, CancellationToken.None);

    private static AccountSumsAnswer Found(decimal credits, decimal debits) =>
        new AccountSumsAnswer.Found(AccountSums.Of(debits: Money.Of(debits, Nzd), credits: Money.Of(credits, Nzd)));

    private static PostingLine DebitOf(GlAccountNumber deposits, decimal amount, long account, long lineNumber) =>
        PostingLine.Of(deposits, Side.Debit, Money.Of(amount, Nzd), AccountId.Of(account), LineNumber.Of(lineNumber));

    /// <summary>
    /// On day 1 a credit of 100.00 for 7001; on day 3 a debit of 30.00 for 7001 and a credit of 5.00 for 7002; on day 4 a credit of 50.00 for
    /// 7001 with the value date of day 2.
    /// </summary>
    private async Task<(GlAccountNumber Cash, GlAccountNumber Deposits, PostingOutcome.Posted BackDated)> TheStory()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());
        await Posted(Asked(Debit(cash, 100m), CreditOf(deposits, 100m, 7001, 1)));
        await OnDay(3);
        await Posted(Asked(DebitOf(deposits, 30m, 7001, 2), Credit(cash, 30m)));
        await Posted(Asked(Debit(cash, 5m), CreditOf(deposits, 5m, 7002, 1)));
        await OnDay(4);
        return (cash, deposits, await Posted(Asked(Debit(cash, 50m), CreditOf(deposits, 50m, 7001, 3)) with { ValueDate = Day(2) }));
    }

    [Test]
    public async Task As_the_books_stand_they_are_over_every_line_that_counts_by_the_value_date()
    {
        await TheStory();

        Assert.That(await Stand(Day(1)), Is.EqualTo(Found(100m, 0m)));
        Assert.That(await Stand(Day(2)), Is.EqualTo(Found(150m, 0m)));
        Assert.That(await Stand(Day(3)), Is.EqualTo(Found(150m, 30m)));
        Assert.That(await Stand(Day(4)), Is.EqualTo(Found(150m, 30m)));
    }

    [Test]
    public async Task At_the_close_of_a_date_they_leave_out_what_was_booked_later()
    {
        await TheStory();

        Assert.That(await Stood(Day(3), Day(1)), Is.EqualTo(Found(100m, 0m)));
        Assert.That(await Stood(Day(3), Day(2)), Is.EqualTo(Found(100m, 0m)));
        Assert.That(await Stood(Day(3), Day(3)), Is.EqualTo(Found(100m, 30m)));
        Assert.That(await Stood(Day(1), Day(1)), Is.EqualTo(Found(100m, 0m)));
    }

    [Test]
    public async Task There_are_none_after_the_business_date_nor_at_a_close_that_has_not_been()
    {
        await TheStory();

        Assert.That(await Stand(Day(5)), Is.EqualTo(new AccountSumsAnswer.AfterBusinessDate(Day(4))));
        Assert.That(await Stood(Day(3), Day(4)), Is.EqualTo(new AccountSumsAnswer.AfterBusinessDate(Day(3))));
        Assert.That(await Stood(Day(4), Day(5)), Is.EqualTo(new AccountSumsAnswer.NotClosed(Day(4))), "the close is looked at before the value date");
        Assert.That(await Stood(Day(0), Day(1)), Is.EqualTo(new AccountSumsAnswer.UnknownBusinessDate()));
        Assert.That(await Stood(Day(9), Day(9)), Is.EqualTo(new AccountSumsAnswer.UnknownBusinessDate()));

        await Closing().Start(Day(4), CancellationToken.None);
        Assert.That(await Stood(Day(4), Day(4)), Is.EqualTo(new AccountSumsAnswer.NotClosed(Day(4))), "a date that is closing has not closed");
        Assert.That(await Stand(Day(4)), Is.EqualTo(Found(150m, 30m)), "they are read whatever the state of the business date");
    }

    [Test]
    public async Task At_a_close_they_never_change()
    {
        var (cash, deposits, backDated) = await TheStory();
        var closes = Enumerable.Range(1, 3).SelectMany(close => Enumerable.Range(1, close).Select(upTo => (Close: Day(close), UpTo: Day(upTo)))).ToList();
        var before = await AtEach();
        await OnDay(5);
        await Reversed(Reversal(backDated.PostingId, (2, 4)));
        await Posted(Asked(DebitOf(deposits, 10m, 7001, 5), Credit(cash, 10m)) with { ValueDate = Day(1) });

        Assert.That(await AtEach(), Is.EqualTo(before));
        Assert.That(before, Has.Count.EqualTo(6).And.All.InstanceOf<AccountSumsAnswer.Found>());
        Assert.That(await Stood(Day(4), Day(2)), Is.EqualTo(Found(150m, 0m)));
        Assert.That(await Stand(Day(2)), Is.EqualTo(Found(150m, 60m)));

        async Task<List<AccountSumsAnswer>> AtEach()
        {
            var answers = new List<AccountSumsAnswer>();
            foreach (var (close, upTo) in closes)
            {
                answers.Add(await Stood(close, upTo));
            }

            return answers;
        }
    }

    [Test]
    public async Task An_account_that_no_line_names_has_two_sums_of_zero_in_its_currency()
    {
        await OnTheSharedDatabase();
        var nobody = AccountId.Of(long.MaxValue);

        Assert.That(await Stand(Today, nobody), Is.EqualTo(Found(0m, 0m)));
        Assert.That(await Stand(Today, nobody, Jpy), Is.EqualTo(new AccountSumsAnswer.Found(AccountSums.Of(Money.Zero(Jpy), Money.Zero(Jpy)))));
    }

    [Test]
    public async Task On_a_core_with_no_business_date_they_are_zero_on_any_day()
    {
        await Empty();

        Assert.That(await Stand(BusinessDate.Of(2099, 1, 1)), Is.EqualTo(Found(0m, 0m)));
        Assert.That(await Stood(Day(1), Day(1)), Is.EqualTo(new AccountSumsAnswer.UnknownBusinessDate()));
    }

    [Test]
    public async Task A_line_of_the_account_in_another_currency_than_the_one_given_is_a_fault()
    {
        await TheStory();

        Assert.That(() => Stand(Day(4), currency: Usd), NUnit.Framework.Throws.InvalidOperationException.With.Message.Contains("7001"));
    }

    [Test]
    public async Task They_do_not_wait_for_a_posting_that_is_held_open()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());
        await Posted(Asked(Debit(cash, 100m), CreditOf(deposits, 100m, 7001, 1)));
        var asked = Asked(Debit(cash, 50m), CreditOf(deposits, 50m, 7001, 2));
        await using var held = new HeldUseCase<PostingOutcome>(Transactions(), (transaction, token) => Engine().Post(transaction, asked, token));
        Assert.That(await held.Gave(), Is.InstanceOf<PostingOutcome.Posted>());

        Assert.That(
            await Sums(TimeSpan.FromMilliseconds(200)).AsTheBooksStand(Account, Nzd, Day(1), CancellationToken.None),
            Is.EqualTo(Found(100m, 0m)));

        await held.End();
        Assert.That(await Stand(Day(1)), Is.EqualTo(Found(150m, 0m)));
    }

    [Test]
    public void The_sums_are_in_one_currency_and_neither_is_below_zero()
    {
        var sums = AccountSums.Of(debits: Money.Of(30m, Nzd), credits: Money.Of(100m, Nzd));

        Assert.That((sums.Debits, sums.Credits), Is.EqualTo((Money.Of(30m, Nzd), Money.Of(100m, Nzd))));
        Assert.That(() => AccountSums.Of(Money.Of(-1m, Nzd), Money.Zero(Nzd)), NUnit.Framework.Throws.ArgumentException);
        Assert.That(() => AccountSums.Of(Money.Zero(Nzd), Money.Of(-1m, Nzd)), NUnit.Framework.Throws.ArgumentException);
        Assert.That(() => AccountSums.Of(Money.Zero(Nzd), Money.Zero(Usd)), NUnit.Framework.Throws.ArgumentException);
    }
}
