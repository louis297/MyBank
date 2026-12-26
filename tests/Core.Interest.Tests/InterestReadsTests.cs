using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R27 to R29: the reads of the interest of an account, of its accruals and of its interest payments.</summary>
public sealed class InterestReadsTests : InterestFixture
{
    private static readonly AccountNumber Nobodys = AccountNumber.Of("99-0001-0989981-001");

    private AccountReading Accounts => new(AccountsStore.Contexts(Database.Core));

    [Test]
    public async Task The_interest_of_an_account_is_what_has_accrued_since_its_last_payment()
    {
        await Start();
        var account = await AccountThatHolds(1940.71m);
        await CloseUpTo(Day(10));

        Assert.That(await InterestOf(account), Is.EqualTo(new AccountInterest(account, Snzd, Unrounded(1.746639m), NzdOf(1.75m), Day(9))));

        await StartTheClose(Day(10));
        Assert.That((await InterestOf(account))!.Accrued, Is.EqualTo(Unrounded(1.746639m)), "while the date is closing");
    }

    [Test]
    public async Task An_account_that_was_just_paid_has_accrued_nothing_through_the_date_of_its_last_accrual()
    {
        await Start();
        var account = await AccountThatHolds(1940.71m);
        await CloseUpTo(Day(10));

        await PayOffCycle(account);

        Assert.That(await InterestOf(account), Is.EqualTo(new AccountInterest(account, Snzd, Unrounded(0m), NzdOf(0m), Day(9))));
    }

    [Test]
    public async Task An_account_with_no_accrual_has_accrued_nothing_and_has_no_date()
    {
        await Start();
        var (none, ofCl, plain) = (await ProductThatPaysNone(), await AccountOfCl(), await AccountThatHolds(0m));
        var paysNone = await AccountThatHolds(1000m, none);

        Assert.That(await InterestOf(plain), Is.EqualTo(new AccountInterest(plain, Snzd, Unrounded(0m), NzdOf(0m), null)));
        await CloseUpTo(Day(2));

        Assert.That(await InterestOf(paysNone), Is.EqualTo(new AccountInterest(paysNone, none, Unrounded(0m), NzdOf(0m), null)));
        Assert.That(await InterestOf(ofCl), Is.EqualTo(new AccountInterest(ofCl, null, Unrounded(0m), NzdOf(0m), null)));
    }

    [Test]
    public async Task The_accruals_of_an_account_are_read_from_a_date_on()
    {
        await Start();
        var (account, another) = (await AccountThatHolds(1940.71m), await AccountThatHolds(1000m));
        await CloseUpTo(Day(10));
        await Debit(account, 808.55m);
        await CloseUpTo(Day(12));

        var page = await AccrualsOf(account, Day(9));

        Assert.That(page.Number, Is.EqualTo(account));
        Assert.That(page.Accruals, Is.EqualTo(new[]
        {
            new Accrual(Day(9), Unrounded(0.194071m), NzdOf(1940.71m), RateSetNumber.First),
            new Accrual(Day(10), Unrounded(0.113216m), NzdOf(1132.16m), RateSetNumber.First),
            new Accrual(Day(11), Unrounded(0.113216m), NzdOf(1132.16m), RateSetNumber.First),
        }));
        Assert.That(page.More, Is.False);
        Assert.That((await AccrualsOf(account, First.AddDays(-1))).Accruals, Has.Count.EqualTo(11), "from a date before the first");
        Assert.That((await AccrualsOf(account, Day(12))).Accruals, Is.Empty, "from a date after the last");
        Assert.That((await AccrualsOf(another, Day(11))).Accruals.Single().Balance, Is.EqualTo(NzdOf(1000m)));
    }

    [Test]
    public async Task A_page_has_a_hundred_accruals_and_says_whether_there_are_more()
    {
        await Start();
        WroteWrongRows = true;
        var account = await AccountThatHolds(0m);
        await Write130Accruals((await IdOf(account)).Value);

        var (first, second) = (await AccrualsOf(account, First), await AccrualsOf(account, Day(101)));

        Assert.That((first.Accruals.Count, first.Accruals[^1].Date, first.More), Is.EqualTo((100, Day(100), true)));
        Assert.That((second.Accruals.Count, second.Accruals[0].Date, second.More), Is.EqualTo((30, Day(101), false)));
        Assert.That((await AccrualsOf(account, Day(31))).More, Is.False, "the last hundred, to the last one");
        Assert.That((await AccrualsOf(account, Day(30))).More, Is.True);
    }

    [Test]
    public async Task The_interest_payments_of_an_account_are_read_after_an_id()
    {
        await Start(Day(29));
        var (account, another) = (await AccountThatHolds(1940.71m), await AccountThatHolds(1000m));
        await CloseUpTo(Day(30));
        await PayOffCycle(account);
        await CloseUpTo(Day(32));

        var page = await PaymentsOf(account, 0);

        var rows = await PaymentsOf(account);
        Assert.That(page.Payments, Is.EqualTo(rows.Select(row => InterestPayment.Of(row, withholding: null))));
        Assert.That(
            page.Payments.Select(payment => (payment.Date, payment.AccruedInterest, payment.Amount, payment.OffCycle, payment.PaidBy)),
            Is.EqualTo(new[] { (Day(30), Unrounded(0.194071m), NzdOf(0.19m), true, "ana"), (Day(31), Unrounded(0.19409m), NzdOf(0.19m), false, "eod") }));
        Assert.That((page.Number, page.More), Is.EqualTo((account, false)));
        Assert.That((await PaymentsOf(account, page.Payments[0].Id.Value)).Payments, Is.EqualTo(new[] { page.Payments[1] }));
        Assert.That((await PaymentsOf(account, page.Payments[1].Id.Value)).Payments, Is.Empty);
        Assert.That((await PaymentsOf(another, 0)).Payments, Has.Count.EqualTo(1));
        Assert.That((await PaymentsOf(await AccountThatHolds(0m), 0)).Payments, Is.Empty, "an account that was never paid");
    }

    [Test]
    public async Task A_page_has_a_hundred_interest_payments_and_says_whether_there_are_more()
    {
        await Start();
        WroteWrongRows = true;
        var account = await AccountThatHolds(0m);
        await Write101Payments((await IdOf(account)).Value);

        var first = await PaymentsOf(account, 0);
        var second = await PaymentsOf(account, first.Payments[^1].Id.Value);

        Assert.That((first.Payments.Count, first.More), Is.EqualTo((100, true)));
        Assert.That((second.Payments.Single().Date, second.More), Is.EqualTo((Day(101), false)));
        Assert.That((await PaymentsOf(account, first.Payments[0].Id.Value)).More, Is.False, "the last hundred, to the last one");
    }

    [Test]
    public async Task An_account_that_nobody_has_is_unknown()
    {
        await Start();

        Assert.That(await InterestOf(Nobodys), Is.Null);
        Assert.That(await new AccrualsReading(InterestStore.Contexts(Database.Core), Accounts).Read(Nobodys, First, CancellationToken.None), Is.Null);
        Assert.That(await new InterestPaymentsReading(InterestStore.Contexts(Database.Core), Accounts).Read(Nobodys, 0, CancellationToken.None), Is.Null);
    }

    private Task<AccountInterest?> InterestOf(AccountNumber account) => new InterestReading(InterestStore.Contexts(Database.Core), Accounts).Read(account, CancellationToken.None);

    private async Task<AccrualPage> AccrualsOf(AccountNumber account, Primitives.BusinessDate from) =>
        (await new AccrualsReading(InterestStore.Contexts(Database.Core), Accounts).Read(account, from, CancellationToken.None))!;

    private async Task<InterestPaymentPage> PaymentsOf(AccountNumber account, long after) =>
        (await new InterestPaymentsReading(InterestStore.Contexts(Database.Core), Accounts).Read(account, after, CancellationToken.None))!;

    /// <summary>Writes an accrual of an account for each of the days 1 to 130, past the code that makes them.</summary>
    private async Task Write130Accruals(long account)
    {
        await using var context = InterestStore.Contexts(Database.Core).Create();
        context.Accruals.AddRange(Enumerable.Range(1, 130).Select(day => new AccrualRecord
        {
            AccountId = account, BusinessDate = Day(day), Currency = Nzd, Amount = Unrounded(0m), Balance = NzdOf(0m), RateSetNumber = 1,
        }));
        await context.SaveChangesAsync();
    }

    /// <summary>Writes an interest payment of an account for each of the days 1 to 101, past the code that makes them, each with a posting that is no payment.</summary>
    private async Task Write101Payments(long account)
    {
        for (var at = 0; at < 101; at++)
        {
            await PostToTheGl(Cash, Pair.Payable, 1m);
        }

        var postings = await PostingsOf(PostingKind.Movement);
        await using var context = InterestStore.Contexts(Database.Core).Create();
        foreach (var (posting, day) in postings.Zip(Enumerable.Range(1, 101)))
        {
            context.InterestPayments.Add(new InterestPaymentRecord
            {
                AccountId = account, BusinessDate = Day(day), Currency = Nzd, AccruedInterest = Unrounded(1m), Amount = NzdOf(1m), PostingId = posting.Id.Value, OffCycle = false,
                PaidBy = "eod", PaidAt = Clock.GetUtcNow(),
            });
            await context.SaveChangesAsync();
        }
    }
}
