using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Openings;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Openings;
using MyBank.Core.Products.Rates;
using MyBank.Primitives;
using MyBank.Testing;
using ProductRequestId = MyBank.Core.Products.Domain.RequestId;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R18 to R20, with R31 and R32 for them: the accruals of a business date.</summary>
public sealed class AccruingTests : InterestFixture
{
    private static readonly AskedBy Local = AskedBy.Of("local");

    [Test]
    public async Task A_close_accrues_a_days_interest_and_books_it()
    {
        await Start();
        var account = await AccountThatHolds(1940.71m);

        await CloseUpTo(Day(2));

        var accrual = (await AccrualsOf(account)).Single();
        Assert.That((accrual.BusinessDate, accrual.Amount, accrual.Balance, accrual.RateSetNumber), Is.EqualTo((First, Unrounded(0.194071m), NzdOf(1940.71m), 1)));
        var row = (await InterestRowOf(account))!;
        Assert.That((row.Amount, row.AccruedThrough), Is.EqualTo((Unrounded(0.194071m), First)));
        var posting = (await PostingsOf(PostingKind.Accrual)).Single();
        Assert.That(
            (posting.Reference.Value, posting.BookingDate, posting.ValueDate, posting.AskedBy, posting.Narrative),
            Is.EqualTo(($"INT-ACC-2026-11-01-{await IdOf(account)}", First, First, "eod", (Narrative?)null)));
        Assert.That(posting.Lines, Is.EqualTo(new[] { PostingLine.Of(Pair.Expense, Side.Debit, NzdOf(0.19m)), PostingLine.Of(Pair.Payable, Side.Credit, NzdOf(0.19m)) }));
        Assert.That(await Kept(account), Is.EqualTo(1940.71m));
    }

    /// <summary>The table "A month of one account, by hand".</summary>
    [Test]
    public async Task The_month_of_the_table()
    {
        await Start();
        var account = await AccountThatHolds(1940.71m);
        await CloseUpTo(Day(5));
        Assert.That(
            (await PostingsOf(PostingKind.Accrual)).Select(posting => posting.Lines[0].Amount.Amount), Is.EqualTo(new[] { 0.19m, 0.20m, 0.19m, 0.20m }), "the GL amounts of the first four days");

        await CloseUpTo(Day(10));
        Assert.That(await AccruedOf(account), Is.EqualTo("1.74663900"));
        await Debit(account, 808.55m);
        await CloseUpTo(Day(22));
        Assert.That(await AccruedOf(account), Is.EqualTo("3.10523100"));
        await Credit(account, 1504.60m);
        await CloseUpTo(Day(25));
        Assert.That(await AccruedOf(account), Is.EqualTo("3.89625900"));
        await Debit(account, 305.84m);
        await CloseUpTo(Day(31));

        Assert.That(await AccruedOf(account), Is.EqualTo("5.29481100"));
        Assert.That(await AccrualsOf(account), Has.Count.EqualTo(30));
        Assert.That(await BalanceOf(Pair.Payable), Is.EqualTo(5.29m));
        Assert.That(await BalanceOf(Pair.Expense), Is.EqualTo(5.29m));
    }

    [Test]
    public async Task Who_gets_an_accrual()
    {
        await Start();
        var (empty, belowZero, dormant, frozen, onHold) =
            (await AccountThatHolds(0m), await AccountThatHolds(0m), await AccountThatHolds(1000m), await AccountThatHolds(1000m), await AccountThatHolds(1000m));
        await TakeBelowZero(belowZero, 5m);
        await ChangeState(dormant, AccountState.Dormant);
        await Freeze(frozen);
        await Hold(onHold, 1000m);
        var (none, before, ofCl, closed) =
            (await AccountThatHolds(1000m, await ProductThatPaysNone()), await AccountThatHolds(1000m, await ProductOfBefore()), await AccountOfCl(), await AccountThatHolds(0m));
        await ChangeState(closed, AccountState.Closed);

        await CloseUpTo(Day(2));

        Assert.That(await Kept(belowZero), Is.EqualTo(-5m));
        foreach (var account in new[] { empty, belowZero })
        {
            Assert.That((await AccrualOf(account, First), await AccruedOf(account)), Is.EqualTo(("0.00000000", "0.00000000")));
        }

        foreach (var account in new[] { dormant, frozen, onHold })
        {
            Assert.That(await AccrualOf(account, First), Is.EqualTo("0.10000000"));
        }

        foreach (var account in new[] { none, before, ofCl, closed })
        {
            Assert.That(await AccrualsOf(account), Is.Empty);
            Assert.That(await InterestRowOf(account), Is.Null);
        }
    }

    [Test]
    public async Task Each_part_of_a_balance_earns_the_rate_of_its_tier()
    {
        await Start();
        var product = await Product(TiersOf((0m, 1.825m), (10000m, 3.65m), (50000m, 5.475m)));
        var (large, edge) = (await AccountThatHolds(60000m, product), await AccountThatHolds(10000.01m, product));

        await CloseUpTo(Day(2));

        Assert.That((await AccrualOf(large, First), await AccrualOf(edge, First)), Is.EqualTo(("6.00000000", "0.50000100")));
    }

    [Test]
    public async Task A_rate_that_changes_holds_from_its_date()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        var changing = new RateChanging(Transactions(), Taking, Clock, NullLogger<RateChanging>.Instance);
        Assert.That(
            await changing.Change(ProductRequestId.Of("change-1"), new RateChange(Snzd, Day(3), Rate(7.3m)), Local, CancellationToken.None), Is.InstanceOf<ChangeRatesOutcome.Changed>());

        await CloseUpTo(Day(4));

        Assert.That(
            (await AccrualsOf(account)).Select(row => (row.RateSetNumber, row.Amount.ToString())), Is.EqualTo(new[] { (1, "0.10000000"), (1, "0.10000000"), (2, "0.20000000") }));
    }

    [Test]
    public async Task An_accrual_is_by_the_balance_at_the_close_and_a_back_dated_credit_changes_none_that_was_made()
    {
        await Start();
        await CloseUpTo(Day(2));
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(3));
        await Credit(account, 1000m, valueDate: Day(2));
        await CloseUpTo(Day(4));

        Assert.That(
            (await AccrualsOf(account)).Select(row => (row.BusinessDate, row.Balance.Amount, row.Amount.ToString())),
            Is.EqualTo(new[] { (Day(2), 1000m, "0.10000000"), (Day(3), 2000m, "0.20000000") }));
    }

    [Test]
    public async Task A_date_counts_as_what_the_day_count_of_the_product_says()
    {
        await Start();
        DayCounts dayCounts = new(new Actual365(), new DayCountOfTheTests());
        var opening = new ProductOpening(Transactions(), Taking, dayCounts, new ChartReading(LedgerStore.Contexts(Database.Core)), Clock, NullLogger<ProductOpening>.Instance);
        var (code, content) = (ProductsFixtures.ProductCode(), ProductContent.Of(ProductName.Of("Of the tests"), Nzd, Deposits, true, DayCountOfTheTests.Called, Rate(3.65m), Pair));
        Assert.That(await opening.Open(code, content, Local, CancellationToken.None), Is.InstanceOf<OpenProductOutcome.Opened>());
        var account = await AccountThatHolds(1000m, code);

        for (var day = 1; day <= 3; day++)
        {
            await StartTheClose(Day(day));
            Assert.That(await Accruing(dayCounts: dayCounts).Accrue(Day(day), CancellationToken.None, CancellationToken.None), Is.EqualTo(new AccrueOutcome.Accrued(1)));
            await Closing.Finish(Day(day), CancellationToken.None);
        }

        Assert.That((await AccrualsOf(account)).Select(row => row.Amount.ToString()), Is.EqualTo(new[] { "0.20277778", "0.00000000", "0.10138889" }));
    }

    [Test]
    public async Task Each_page_makes_one_posting_under_its_lowest_account_id()
    {
        await Start();
        var accounts = await FiveAccounts();
        await StartTheClose(First);

        Assert.That(await Accrue(First, page: 2), Is.EqualTo(new AccrueOutcome.Accrued(5)));

        Assert.That(
            (await PostingsOf(PostingKind.Accrual)).Select(posting => posting.Reference.Value),
            Is.EqualTo(new[] { accounts[0], accounts[2], accounts[4] }.Select(account => $"INT-ACC-2026-11-01-{IdOf(account).Result}")));
        Assert.That(await BalanceOf(Pair.Payable), Is.EqualTo(0.50m));
    }

    [Test]
    public async Task A_page_whose_accruals_round_to_nothing_makes_no_posting()
    {
        await Start();
        var account = await AccountThatHolds(5m);

        await CloseUpTo(Day(2));

        Assert.That(await AccrualOf(account, First), Is.EqualTo("0.00050000"));
        Assert.That(await PostingsOf(PostingKind.Accrual), Is.Empty);
    }

    [Test]
    public async Task Products_with_other_GL_accounts_of_interest_have_their_own_lines()
    {
        await Start();
        await AccountThatHolds(1000m);
        await AccountThatHolds(2000m, await Product(Rate(3.65m), await Database.OpenInterestGlAccounts(Nzd, Clock)));

        await CloseUpTo(Day(2));

        var lines = (await PostingsOf(PostingKind.Accrual)).Single().Lines;
        Assert.That(lines.Select(line => line.Side), Is.EqualTo(new[] { Side.Debit, Side.Credit, Side.Debit, Side.Credit }));
        Assert.That(lines.Select(line => line.Amount.Amount), Is.EquivalentTo(new[] { 0.10m, 0.10m, 0.20m, 0.20m }));
    }

    /// <summary>Where the work is cut off: before a page, or inside it, and there after its accruals or after its posting.</summary>
    public enum Place
    {
        Before,
        AfterTheAccruals,
        AfterThePosting,
    }

    [Test]
    public async Task Cut_off_at_any_place_it_is_done_by_the_next_run([Values(1, 2, 3)] int page, [Values] Place place)
    {
        await Start();
        var accounts = await FiveAccounts();
        await StartTheClose(First);
        var firstOfThePage = accounts[(page - 1) * 2];
        var reference = $"INT-ACC-2026-11-01-{await IdOf(firstOfThePage)}";

        switch (place)
        {
            case Place.Before:
                Assert.That(await StoppedBefore(page), Is.EqualTo(new AccrueOutcome.Stopped()));
                break;
            case Place.AfterTheAccruals:
                await CutOff("Posting", $"PostingReference <> N'{reference}'");
                Assert.That(() => Accrue(First, page: 2), Throws.Exception);
                await CutOffNoMore("Posting");
                break;
            default:
                await AsTheOwner(
                    "CREATE TRIGGER core.PostingLineOfTheTest ON core.PostingLine AFTER INSERT AS " +
                    $"IF EXISTS (SELECT 1 FROM inserted JOIN core.Posting AS posting ON posting.PostingId = inserted.PostingId WHERE posting.PostingReference = N'{reference}') THROW 50001, N'Cut off.', 1;");
                Assert.That(() => Accrue(First, page: 2), Throws.Exception);
                await AsTheOwner("DROP TRIGGER core.PostingLineOfTheTest");
                break;
        }

        Assert.That(await Accrued(accounts), Is.EqualTo(accounts.Select((_, at) => at < (page - 1) * 2)), "the pages that committed, and no other");
        Assert.That(await BalanceOf(Pair.Payable), Is.EqualTo(0.10m * (page - 1) * 2));

        Assert.That(await Accrue(First, page: 2), Is.EqualTo(new AccrueOutcome.Accrued(5)));

        foreach (var account in accounts)
        {
            Assert.That(await AccrualsOf(account), Has.Count.EqualTo(1));
            Assert.That(await AccruedOf(account), Is.EqualTo("0.10000000"));
        }

        Assert.That(await BalanceOf(Pair.Payable), Is.EqualTo(0.50m));
    }

    [Test]
    public async Task For_a_date_that_is_not_closing_it_writes_nothing()
    {
        await Start();
        var account = await AccountThatHolds(1000m);

        Assert.That(await Accrue(First), Is.EqualTo(new AccrueOutcome.NotClosing(NotClosingReason.Open)));
        Assert.That(await AccrualsOf(account), Is.Empty);

        await CloseUpTo(Day(2));
        Assert.That(await Accrue(First), Is.EqualTo(new AccrueOutcome.NotClosing(NotClosingReason.Closed)));
        Assert.That(await AccrualsOf(account), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Two_at_once_and_one_more_after_them_make_one_accrual_for_each_account()
    {
        await Start();
        var accounts = await FiveAccounts();
        await StartTheClose(First);

        var both = await Task.WhenAll(Accrue(First, page: 2), Accrue(First, page: 2));

        Assert.That(both, Is.All.EqualTo(new AccrueOutcome.Accrued(5)));
        Assert.That(await Accrue(First, page: 2), Is.EqualTo(new AccrueOutcome.Accrued(5)), "a run after it has ended");
        foreach (var account in accounts)
        {
            Assert.That(await AccrualsOf(account), Has.Count.EqualTo(1));
            Assert.That(await AccruedOf(account), Is.EqualTo("0.10000000"));
        }

        Assert.That(await PostingsOf(PostingKind.Accrual), Has.Count.EqualTo(3));
        Assert.That(Meter.Of(InterestMeter.Accruals).Sum(its => its.Value), Is.EqualTo(5));
    }

    [Test]
    public async Task It_reads_no_clock()
    {
        Assert.That(typeof(Accruing).GetConstructors().Single().GetParameters().Select(its => its.ParameterType), Has.None.EqualTo(typeof(TimeProvider)));
        await Start();
        var account = await AccountThatHolds(1940.71m);
        await StartTheClose(First);
        Clock.Advance(TimeSpan.FromDays(365));

        Assert.That(await Accrue(First), Is.EqualTo(new AccrueOutcome.Accrued(1)));

        Assert.That(await AccrualOf(account, First), Is.EqualTo("0.19407100"));
    }

    [Test]
    public async Task A_page_waits_for_no_lock_on_an_account_and_gives_up_without_the_lock_on_the_business_date()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await StartTheClose(First);
        await using (await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive"))
        {
            Assert.That(await Accruing(lockTimeout: Brief).Accrue(First, CancellationToken.None, CancellationToken.None), Is.EqualTo(new AccrueOutcome.TryAgainLater()));
        }

        await using (await HeldBalance.AsAPosting(Database, account))
        {
            Assert.That(await Accruing(lockTimeout: Brief).Accrue(First, CancellationToken.None, CancellationToken.None), Is.EqualTo(new AccrueOutcome.Accrued(1)));
        }
    }

    [Test]
    public async Task What_is_logged_and_counted_names_no_account_and_no_amount()
    {
        await Start();
        await FiveAccounts();
        await StartTheClose(First);

        await Accrue(First, page: 2);

        Assert.That(AccruingLog.At(LogLevel.Debug), Has.Count.EqualTo(3));
        Assert.That(AccruingLog.At(LogLevel.Information).Select(entry => entry.Message), Is.EqualTo(new[] { "The interest of the business date 2026-11-01 is accrued: it has 5 accruals." }));
        Assert.That(AccruingLog.Entries, Has.Count.EqualTo(4));
        Assert.That(AccruingLog.Entries.Select(entry => entry.Message), Has.None.Contains("99-0001").And.None.Contains("0.1"));
        Assert.That(Meter.Of(InterestMeter.Accruals).Select(its => its.Value), Is.EqualTo(new[] { 2, 2, 1 }));
    }

    /// <summary>Opens five accounts that each hold 1,000.00, which earns 0.10 a day.</summary>
    private async Task<IReadOnlyList<AccountNumber>> FiveAccounts()
    {
        var accounts = new List<AccountNumber>();
        for (var at = 0; at < 5; at++)
        {
            accounts.Add(await AccountThatHolds(1000m));
        }

        return accounts;
    }

    /// <summary>Runs it with pages of two, and signals the stop before the page with this number.</summary>
    private async Task<AccrueOutcome> StoppedBefore(int page)
    {
        using var stop = new CancellationTokenSource();
        if (page == 1)
        {
            await stop.CancelAsync();
        }

        return await Accruing(2, new AfterPages<Accruing>(page - 1, stop.CancelAsync)).Accrue(First, stop.Token, CancellationToken.None);
    }

    private async Task<IReadOnlyList<bool>> Accrued(IEnumerable<AccountNumber> accounts)
    {
        var accrued = new List<bool>();
        foreach (var account in accounts)
        {
            accrued.Add((await AccrualsOf(account)).Count > 0);
        }

        return accrued;
    }

    /// <summary>Credits an account with money, debits it, and reverses the credit, so that the account is below zero by that money.</summary>
    private async Task TakeBelowZero(AccountNumber account, decimal amount)
    {
        var postings = new AccountPostings(Transactions(), Taking, Engine, Postings, NullLogger<AccountPostings>.Instance);
        var credit = (AccountPostingOutcome.Posted)await postings.Credit(LedgerFixtures.PostingReference(), account, NzdOf(amount), Cash, null, null, Local, CancellationToken.None);
        await Debit(account, amount);
        var reversing = new PostingReversing(Transactions(), Taking, Engine, Postings, NullLogger<PostingReversing>.Instance);
        Assert.That(await reversing.Reverse(LedgerFixtures.PostingReference(), credit.PostingId, null, Local, CancellationToken.None), Is.InstanceOf<AccountPostingOutcome.Posted>());
    }

    private async Task ChangeState(AccountNumber account, AccountState state) => Assert.That(
        await new AccountStateChanging(Transactions(), Taking, Clock, NullLogger<AccountStateChanging>.Instance).Change(
            AccountsFixtures.RequestId(), account, state, StatedReason.Of("Test change"), Local, CancellationToken.None),
        Is.InstanceOf<ChangeAccountStateOutcome.Changed>());

    private async Task Freeze(AccountNumber account) => Assert.That(
        await new AccountFreezePlacing(Transactions(), Taking, Clock, NullLogger<AccountFreezePlacing>.Instance).Place(
            AccountsFixtures.RequestId(), account, FreezeBlocks.AllActivity, StatedReason.Of("Test freeze"), Local, CancellationToken.None),
        Is.InstanceOf<PlaceAccountFreezeOutcome.Placed>());

    private async Task Hold(AccountNumber account, decimal amount) => Assert.That(
        await new HoldPlacing(Transactions(), Taking, Clock, NullLogger<HoldPlacing>.Instance).Place(
            AccountsFixtures.RequestId(), account, NzdOf(amount), StatedReason.Of("Test hold"), Local, CancellationToken.None),
        Is.InstanceOf<PlaceHoldOutcome.Placed>());
}
