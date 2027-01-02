using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using ProductCode = MyBank.Core.Products.Domain.ProductCode;

namespace MyBank.Core.Accounts.Tests;

/// <summary>MG3 R14 to R16, R19, R25 and R26: taking on accounts that were kept elsewhere before, in a module transaction of the test.</summary>
public sealed class AccountsTakingOnTests : TakingOnFixture
{
    [Test]
    public void The_request_id_of_an_account_that_is_taken_on_has_its_account_number()
    {
        Assert.That(() => TakingOnRequestIds.OfAnAccount(TheNumber).Value, Is.EqualTo("TKO-A-99-0001-0000037-000"));
        Assert.That(() => TakingOnRequestIds.OfAnAccount(AccountNumber.Of(new string('9', 29))).Value, Has.Length.EqualTo(35));
        Assert.That(() => TakingOnRequestIds.OfAnAccount(AccountNumber.Of(new string('9', 30))), Throws.ArgumentException);
    }

    [Test]
    public void An_account_brings_no_balance_below_zero()
    {
        var product = ProductCode.Of("CNZD");

        Assert.That(Brought(product, 0).Balance, Is.EqualTo(NzdOf(0m)));
        Assert.That(() => Brought(product, -0.01m), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public async Task An_account_is_taken_on_with_its_number_its_balance_and_its_days()
    {
        await ReadyToTakeOn();
        var (deposits, askedAt) = (await Deposits(), Clock.GetUtcNow());
        var product = await Product(under: deposits);

        var answer = (await TakeOn([Brought(product)], batch: 7)).SingleOrDefault();

        Assert.That(answer, Is.InstanceOf<AccountTakingOnAnswer.TakenOn>());
        var its = (AccountTakingOnAnswer.TakenOn)answer!;
        Assert.That((its.Product, its.Currency), Is.EqualTo((product, Nzd)));
        var row = (await Row(TheNumber))!;
        Assert.That(
            (row.AccountId, row.CustomerNumber, row.ProductCode, row.Currency, row.GlAccountNumber, row.OpenedOn, row.OpenedBy),
            Is.EqualTo((its.Id.Value, TheCustomer.Value, product.Value, Nzd, deposits.Value, TheDate, "load")));
        Assert.That((row.OpenedAt, row.RequestId), Is.EqualTo((askedAt, "TKO-A-99-0001-0000037-000")));
        Assert.That(await BalanceRow(TheNumber), Is.EqualTo(Holds(NzdOf(1250m), 1, BusinessDate.Of(2026, 11, 20))));
        var record = (await TakeOnRecord(its.Id))!;
        Assert.That(
            (record.BatchNumber, record.AsAt, record.OpenedOn, record.FirstOpenedOn, record.UnusedSince),
            Is.EqualTo((7, AsAt, TheDate, BusinessDate.Of(2025, 3, 22), BusinessDate.Of(2026, 11, 20))));
        Assert.That(await Count(NumberSeries.Account), Is.Zero, "no number was issued");
    }

    [Test]
    public async Task The_balance_comes_into_the_books_by_an_opening_posting_against_the_migration_transit_account()
    {
        await ReadyToTakeOn();
        var deposits = await Deposits();

        var account = await TakenOn(Brought(await Product(under: deposits)));

        var posting = await OpeningPosting(account);
        Assert.That(posting, Is.Not.Null);
        Assert.That(
            (posting!.Kind, posting.BookingDate, posting.ValueDate, posting.AskedBy, posting.Narrative, posting.Reverses),
            Is.EqualTo((PostingKind.Opening, TheDate, TheDate, "load", (Narrative?)null, (PostingId?)null)));
        Assert.That(posting.Lines, Is.EqualTo(new[]
        {
            PostingLine.Of(Transit, Side.Debit, NzdOf(1250m)), PostingLine.Of(deposits, Side.Credit, NzdOf(1250m), account, LineNumber.Of(1)),
        }));
        Assert.That((await BalanceOf(Transit), await BalanceOf(deposits)), Is.EqualTo((NzdOf(1250m), NzdOf(1250m))));
    }

    [Test]
    public async Task An_account_that_brings_nothing_has_no_posting_and_needs_no_migration_transit_account()
    {
        await ReadyToTakeOn();

        var answers = await TakeOn([Brought(await Product(), balance: 0)], transit: new Dictionary<Currency, GlAccountNumber>());

        Assert.That(answers, Has.One.InstanceOf<AccountTakingOnAnswer.TakenOn>());
        Assert.That(await BalanceRow(TheNumber), Is.EqualTo(Holds(NzdOf(0m), 0, BusinessDate.Of(2026, 11, 20))));
        Assert.That(await Counts(), Is.EqualTo((1, 1, 1, 0)));
    }

    [Test]
    public async Task The_accounts_of_a_page_are_booked_each_against_the_migration_transit_account_of_its_currency()
    {
        await ReadyToTakeOn(Usd);
        var (inNzd, inUsd) = (await Product(), await Product(Usd));

        var answers = await TakeOn([Brought(inNzd), Brought(inUsd, 70m, Number(1), Usd), Brought(inNzd, 30m, Number(2))]);

        Assert.That(answers, Has.Length.EqualTo(3).And.All.InstanceOf<AccountTakingOnAnswer.TakenOn>());
        Assert.That((await BalanceOf(Transit), await BalanceOf(TakingOnFixtures.MigrationTransit(Usd))), Is.EqualTo((NzdOf(1280m), Money.Of(70m, Usd))));
    }

    [Test]
    public async Task An_account_that_cannot_be_taken_on_is_refused_with_the_first_reason_and_the_others_of_its_page_are_taken_on()
    {
        await ReadyToTakeOn(Usd);
        var (product, inUsd) = (await Product(), await Product(Usd));
        var good = Brought(product);
        var (dayAfter, unknown) = (AsAt.AddDays(1), ProductCode.Of("NONE"));

        var refused = new (AccountToTakeOn Account, AccountTakingOnRefusal Reason)[]
        {
            (good with { Number = AccountNumber.Of("99-0001-0500007-000"), Customer = CustomerNumber.Of("C000099") }, new AccountTakingOnRefusal.AccountNumberOfTheCore()),
            (good with { Number = Number(1), Customer = CustomerNumber.Of("C000099"), Product = unknown }, new AccountTakingOnRefusal.UnknownCustomer()),
            (good with { Number = Number(2), Product = unknown, FirstOpenedOn = dayAfter }, new AccountTakingOnRefusal.UnknownProduct()),
            (good with { Number = Number(3), Product = inUsd, FirstOpenedOn = dayAfter }, new AccountTakingOnRefusal.WrongCurrency(Usd)),
            (good with { Number = Number(4), FirstOpenedOn = dayAfter }, new AccountTakingOnRefusal.DayAfterTheDayAsAt()),
            (good with { Number = Number(5), UnusedSince = dayAfter }, new AccountTakingOnRefusal.DayAfterTheDayAsAt()),
        };

        var answers = await TakeOn([.. refused.Select(its => its.Account), good with { FirstOpenedOn = AsAt, UnusedSince = AsAt }]);

        Assert.That(answers.SkipLast(1), Is.EqualTo(refused.Select(its => Refused(its.Reason))));
        Assert.That(answers.LastOrDefault(), Is.InstanceOf<AccountTakingOnAnswer.TakenOn>());
        Assert.That(await Counts(), Is.EqualTo((1, 1, 1, 1)), "nothing of the others was written");
    }

    [Test]
    public async Task A_balance_needs_a_migration_transit_account_that_can_take_the_other_side()
    {
        await ReadyToTakeOn(Usd);
        var account = Brought(await Product());
        var reason = Refused(new AccountTakingOnRefusal.NoMigrationTransitAccount(Nzd));

        foreach (var (what, transit) in new (string, GlAccountNumber?)[]
        {
            ("none is named", null), ("the chart has no such GL account", GlAccountNumber.Of("9999-NZD")), ("it is in USD", TakingOnFixtures.MigrationTransit(Usd)),
            ("accounts stand under it", await Deposits()),
        })
        {
            var named = new Dictionary<Currency, GlAccountNumber>();
            if (transit is not null)
            {
                named.Add(Nzd, transit);
            }

            Assert.That(await TakeOn([account], transit: named), Is.EqualTo(new[] { reason }), what);
        }

        Assert.That(await Counts(), Is.EqualTo((0, 0, 0, 0)));
    }

    [Test]
    public async Task The_same_account_again_is_told_so_whatever_has_become_of_it()
    {
        await ReadyToTakeOn();
        var (one, other) = (Brought(await Product()), Brought(await Product(), 0m, Number(1)));
        var id = await TakenOn(one);
        var ofTheOther = await TakenOn(other);
        await Posted(Credit(TheNumber, NzdOf(10m), await Cash()));
        await Posted(Credit(Number(1), NzdOf(10m), await Cash()));
        var before = await Counts();

        Assert.That(await TakeOn([one, other]), Is.EqualTo(new[] { new AccountTakingOnAnswer.AlreadyTakenOn(id), new AccountTakingOnAnswer.AlreadyTakenOn(ofTheOther) }));

        Assert.That(await Counts(), Is.EqualTo(before));
        Assert.That((await BalanceRow(TheNumber))!.Kept, Is.EqualTo(NzdOf(1260m)));
    }

    [Test]
    public async Task An_account_number_that_an_account_has_with_anything_else_is_refused()
    {
        await ReadyToTakeOn();
        await Database.TakeOnCustomer("C000006", clock: Clock);
        var (product, empty) = (await Product(), Number(1));
        var brought = Brought(product);
        await TakenOn(brought);
        await TakenOn(brought with { Number = empty, Balance = NzdOf(0m) });
        var before = await Counts();

        foreach (var another in new[]
        {
            brought with { Balance = NzdOf(1250.01m) },
            brought with { Balance = NzdOf(0m) },
            brought with { Number = empty },
            brought with { FirstOpenedOn = BusinessDate.Of(2025, 3, 23) },
            brought with { UnusedSince = BusinessDate.Of(2026, 11, 21) },
            brought with { Customer = CustomerNumber.Of("C000006") },
            brought with { Product = await Product() },
        })
        {
            Assert.That(await TakeOn([another]), Is.EqualTo(new[] { Refused(new AccountTakingOnRefusal.AccountNumberUsed()) }), $"{another}");
        }

        Assert.That(await TakeOn([brought], batch: 2), Is.EqualTo(new[] { Refused(new AccountTakingOnRefusal.AccountNumberUsed()) }), "another batch");
        Assert.That(await Counts(), Is.EqualTo(before));
    }

    [Test]
    public async Task An_account_that_the_core_opened_is_not_one_that_it_took_on()
    {
        Rule = new NewZealandAccountNumberRule("99", "0001", 0, 49_999);
        await ReadyToTakeOn();
        var product = await Product();
        var opened = await Account(new AccountContent(TheCustomer, product));
        Rule = NewZealandAccountNumberRule.OfTheNewCore;

        Assert.That(
            await TakeOn([Brought(product, 0m, opened) with { FirstOpenedOn = AsAt, UnusedSince = AsAt }]),
            Is.EqualTo(new[] { Refused(new AccountTakingOnRefusal.AccountNumberUsed()) }));
    }

    [Test]
    public async Task One_account_number_twice_in_a_page_is_taken_on_once()
    {
        await ReadyToTakeOn();
        var account = Brought(await Product());

        var answers = await TakeOn([account, account, account with { Balance = NzdOf(1m) }]);

        Assert.That(answers, Has.Length.EqualTo(3));
        Assert.That(answers[0], Is.InstanceOf<AccountTakingOnAnswer.TakenOn>());
        Assert.That(
            answers[1..],
            Is.EqualTo(new[] { new AccountTakingOnAnswer.AlreadyTakenOn(await IdOf(TheNumber)), Refused(new AccountTakingOnRefusal.AccountNumberUsed()) }));
        Assert.That(await Counts(), Is.EqualTo((1, 1, 1, 1)));
    }

    [Test]
    public async Task Of_two_at_once_that_bring_one_account_one_takes_it_on_and_the_other_is_told_so()
    {
        await ReadyToTakeOn();
        var account = Brought(await Product());
        using var meeting = new MeetingClock(Clock);

        var answers = await MeetingClock.Both(() => TakeOn([account], time: meeting), () => TakeOn([account], time: meeting));

        var id = await IdOf(TheNumber);
        Assert.That(
            answers.Select(its => its.SingleOrDefault()),
            Is.EquivalentTo(new AccountTakingOnAnswer[] { new AccountTakingOnAnswer.TakenOn(id, account.Product, Nzd), new AccountTakingOnAnswer.AlreadyTakenOn(id) }));
        Assert.That(await Counts(), Is.EqualTo((1, 1, 1, 1)));
    }

    [Test]
    public async Task While_the_core_is_not_taking_business_nothing_is_written()
    {
        await ReadyToTakeOn();
        var account = Brought(await Product());
        await StartTheClose(TheDate);

        Assert.That(await TakingOn([account]), Is.InstanceOf<AccountsTakingOnOutcome.NotTakingBusiness>());
        Assert.That(await Counts(), Is.EqualTo((0, 0, 0, 0)));
    }

    /// <summary>
    /// On the real calendar the date may come to its end between two accounts: each opening posting takes it again. The operation rolls nothing back, and its caller lets
    /// nothing of the page stay.
    /// </summary>
    [TestCase(1)]
    [TestCase(2)]
    public async Task When_the_date_comes_to_its_end_within_a_page_the_core_is_no_longer_taking_business(int reads)
    {
        await ReadyToTakeOn();
        var (product, before) = (await Product(), await Counts());
        await Statements.Scalar(Database.Owner, "UPDATE core.FirstBusinessDate SET CalendarMode = N'realCalendar'");
        var taking = new BusinessDateTaking(Calendar, new MidnightClock(Calendar, TheDate, reads));
        AccountsTakingOnOutcome? outcome = null;

        Assert.That(
            () => TakingOn([Brought(product), Brought(product, number: Number(1))], taking: taking, then: its => throw new TimeoutException($"{outcome = its}")),
            Throws.InstanceOf<TimeoutException>());

        Assert.That(outcome, Is.EqualTo(new AccountsTakingOnOutcome.NotTakingBusiness(NotTakingBusinessReason.Due)));
        Assert.That(await Counts(), Is.EqualTo(before));
    }

    [Test]
    public async Task As_at_another_day_than_the_one_before_the_business_date_is_a_mistake_of_the_caller([Values(4, 6)] int day)
    {
        await ReadyToTakeOn();
        var account = Brought(await Product());

        Assert.That(() => TakingOn([account], asAt: BusinessDate.Of(2026, 12, day)), Throws.ArgumentException);
        Assert.That(await Counts(), Is.EqualTo((0, 0, 0, 0)));
    }

    [Test]
    public async Task When_the_ledger_does_not_take_an_opening_posting_nothing_of_the_page_stays()
    {
        await ReadyToTakeOn();
        WroteWrongRows = true;
        var (product, cash) = (await Product(), await Cash());
        var last = await TakenOn(Brought(product, 0m, Number(1)));
        var its = OpeningReferences.OfAnAccount(TakingOnFixtures.Batch, AccountId.Of(last.Value + 2));
        var engine = new PostingEngine(Taking, Clock);
        await Transactions().RecordOnce(
            (transaction, token) => engine.Post(
                transaction,
                new PostingAsked(its, PostingKind.Movement, null, AskedBy.Of("local"), null, [PostingLine.Of(cash, Side.Debit, NzdOf(1m)), PostingLine.Of(Transit, Side.Credit, NzdOf(1m))]),
                token),
            CancellationToken.None);
        var before = await Counts();

        Assert.That(() => TakeOn([Brought(product, 5m, Number(2)), Brought(product)]), Throws.InvalidOperationException);

        Assert.That(await Counts(), Is.EqualTo(before));
    }

    [Test]
    public async Task An_account_that_was_taken_on_is_credited_and_debited_like_any_other()
    {
        await ReadyToTakeOn();
        await TakenOn(Brought(await Product()));
        var cash = await Cash();
        await OnDate(TheDate.AddDays(1));

        await Posted(Credit(TheNumber, NzdOf(10m), cash));
        await Posted(Debit(TheNumber, NzdOf(1260m), cash, valueDate: TheDate));

        Assert.That(await BalanceRow(TheNumber), Is.EqualTo(Holds(NzdOf(0m), 3, TheDate.AddDays(1))), "each is a use, by its booking date");
        await Refuses(Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(0m))), reference => Debit(TheNumber, NzdOf(0.01m), cash, reference), TheNumber);
        await Refuses(
            Refused(new AccountPostingRefusal.ValueDateBeforeOpening(TheNumber, TheDate)), reference => Credit(TheNumber, NzdOf(1m), cash, reference, valueDate: AsAt), TheNumber);
    }

    [Test]
    public async Task An_account_that_is_opened_afterwards_gets_the_first_number_that_the_core_issues()
    {
        await ReadyToTakeOn();
        var product = await Product();
        await TakenOn(Brought(product));

        Assert.That(await Account(new AccountContent(TheCustomer, product)), Is.EqualTo(AccountNumber.Of("99-0001-0500007-000")));
    }

    /// <summary>An account number that the core does not issue, and that no other place gives.</summary>
    private static AccountNumber Number(int place) => TakingOnFixtures.NumberKeptElsewhere(100 + place);
}
