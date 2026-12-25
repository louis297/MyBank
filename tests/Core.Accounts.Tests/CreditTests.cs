using System.Reflection;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL7 R9, R11 to R15 and R20: a credit.</summary>
public sealed class CreditTests : AccountPostingFixture
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200);

    [Test]
    public async Task A_credit_is_a_posting_of_two_lines_and_moves_the_balance_of_the_account()
    {
        await OnTheSharedDatabase();
        var (cash, deposits, reference) = (await Cash(), await Deposits(), NewReference());
        var account = await NewAccount(deposits);

        var outcome = await Credit(account, NzdOf(500m), cash, reference, "Paid in");

        Assert.That(outcome, Is.InstanceOf<AccountPostingOutcome.Posted>());
        var posting = await Postings.Read(reference, CancellationToken.None);
        Assert.That(outcome, Is.EqualTo(new AccountPostingOutcome.Posted(posting!.Id, Today, Today)));
        Assert.That((posting.Kind, posting.AskedBy, posting.Narrative, posting.RecordedAt), Is.EqualTo((PostingKind.Movement, "local", Narrative.Of("Paid in"), Afternoon)));
        Assert.That(posting.Lines, Is.EqualTo(new[]
        {
            PostingLine.Of(cash, Side.Debit, NzdOf(500m)),
            PostingLine.Of(deposits, Side.Credit, NzdOf(500m), await IdOf(account), LineNumber.Of(1)),
        }));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(500m), 1)));
        Assert.That((await BalanceOf(cash), await BalanceOf(deposits)), Is.EqualTo((NzdOf(500m), NzdOf(500m))));

        var second = await Posted(Credit(account, NzdOf(20m), cash));
        Assert.That(second.Lines[1].LineNumber, Is.EqualTo(LineNumber.Of(2)));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(520m), 2)));
    }

    [Test]
    public async Task A_credit_reads_in_its_own_transaction_and_takes_no_second_connection()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        var postings = new AccountPostings(Transactions(), Taking, new PostingEngine(Taking, Clock), PostingsWithNoConnection, PostingLog);
        AccountPostingOutcome? outcome = null;

        Assert.That(
            async () => outcome = await postings.Credit(NewReference(), account, NzdOf(5m), cash, null, null, AskedBy.Of("local"), CancellationToken.None),
            Throws.Nothing);

        Assert.That(outcome, Is.InstanceOf<AccountPostingOutcome.Posted>());
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(5m), 1)));
    }

    [TestCase("USD", "0.50")]
    [TestCase("JPY", "100")]
    [TestCase("KWD", "1.005")]
    public async Task A_credit_is_in_the_currency_of_the_account(string code, string amount)
    {
        await OnTheSharedDatabase();
        var currency = Currency.FromCode(code);
        Assert.That(Money.TryRead(amount, currency, out var money), Is.True);
        var account = await NewAccount(currency: currency);

        await Posted(Credit(account, money!, await Cash(currency)));

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(money!, 1)));
    }

    [Test]
    public async Task A_credit_is_refused_for_a_reason_of_the_banks_business_and_leaves_nothing()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        var nobodys = AccountNumber.Of($"{account.Value[..^3]}001");
        Assert.That(Rule.Read(nobodys.Value), Is.EqualTo(nobodys), "the rule reads it");

        await Refuses(new AccountPostingRefusal.UnknownAccount(nobodys), reference => Credit(nobodys, NzdOf(1m), cash, reference));
        await Refuses(new AccountPostingRefusal.UnknownAccount(nobodys), reference => Credit(nobodys, NzdOf(1m), GlAccountNumber.Of("NOBODY"), reference));
        await Refuses(new AccountPostingRefusal.WrongCurrency(account, Nzd), reference => Credit(account, Money.Of(1m, Usd), cash, reference));

        Assert.That(await BalanceRow(account), Is.EqualTo(AccountBalance.OfANewAccount(Nzd)));

        async Task Refuses(AccountPostingRefusal reason, Func<PostingReference, Task<AccountPostingOutcome>> asked)
        {
            var reference = NewReference();
            Assert.That(await asked(reference), Is.EqualTo(Refused(reason)));
            Assert.That(await Postings.Read(reference, CancellationToken.None), Is.Null);
            var entry = PostingLog.Entries[^1];
            Assert.That((entry.Level, entry.Message), Is.EqualTo((LogLevel.Information, $"Refused the credit {reference}: {reason.Word}.")));
        }
    }

    [Test]
    public async Task A_credit_is_refused_for_the_ledgers_reason_and_leaves_nothing()
    {
        await OnTheSharedDatabase();
        var (deposits, inUsd, nobodys) = (await Deposits(), await Cash(Usd), GlAccountNumber.Of("NOBODY"));
        var account = await NewAccount(deposits);

        var reference = NewReference();
        Assert.That(await Credit(account, NzdOf(1m), nobodys, reference), Is.EqualTo(RefusedByTheLedger(new RefusalReason.UnknownGlAccount(1, nobodys))));
        Assert.That(await Credit(account, NzdOf(1m), inUsd, reference), Is.EqualTo(RefusedByTheLedger(new RefusalReason.WrongCurrency(1, Usd))));
        Assert.That(await Credit(account, NzdOf(1m), deposits, reference), Is.EqualTo(RefusedByTheLedger(new RefusalReason.MissingAccount(1))));

        Assert.That(await Postings.Read(reference, CancellationToken.None), Is.Null);
        Assert.That(await BalanceRow(account), Is.EqualTo(AccountBalance.OfANewAccount(Nzd)));
        Assert.That(PostingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[] { "unknownGlAccount", "wrongCurrency", "missingAccount" }.Select(word =>
            (LogLevel.Information, $"Refused the credit {reference}: {word}."))));

        var posting = await Posted(Credit(account, NzdOf(1m), await Cash(), reference));
        Assert.That(posting.Lines[1].LineNumber, Is.EqualTo(LineNumber.Of(1)), "a refusal uses nothing up");
    }

    [Test]
    public async Task A_credit_is_logged_once_it_is_posted_with_no_money_and_no_narrative()
    {
        await OnTheSharedDatabase();
        var (account, reference) = (await NewAccount(), NewReference());

        var posting = await Posted(Credit(account, NzdOf(123.45m), await Cash(), reference, "Paid in"));

        Assert.That(PostingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Posted {posting.Id}, {reference}: a credit on {account}, booked on 2030-01-01 with the value date 2030-01-01, which local asked for."),
        }));
    }

    [Test]
    public async Task A_credit_is_to_be_tried_again_later_while_the_core_takes_no_business()
    {
        await InFastForward();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());
        await StartAlone();

        Assert.That(await Credit(account, NzdOf(1m), cash, reference), Is.EqualTo(new AccountPostingOutcome.TryAgainLater()));

        Assert.That(await Postings.Read(reference, CancellationToken.None), Is.Null);
        Assert.That(await BalanceRow(account), Is.EqualTo(AccountBalance.OfANewAccount(Nzd)));
        Assert.That(PostingLog.Entries, Is.Empty);
    }

    [Test]
    public async Task A_credit_is_to_be_tried_again_later_on_a_core_with_no_business_date()
    {
        await Empty();

        Assert.That(
            await Credit(AccountNumber.Of("99-0001-0500007-000"), NzdOf(1m), GlAccountNumber.Of("1010-NZD")),
            Is.EqualTo(new AccountPostingOutcome.TryAgainLater()));

        Assert.That(await BalanceRows(), Is.Zero);
    }

    [Test]
    public async Task A_credit_is_booked_on_the_business_date()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        Assert.That((await Posted(Credit(account, NzdOf(1m), cash))).BookingDate, Is.EqualTo(First));

        Assert.That(await Closing().Close(First, CancellationToken.None), Is.InstanceOf<CloseOutcome.Closed>());

        var next = await Posted(Credit(account, NzdOf(1m), cash));
        Assert.That((next.BookingDate, next.ValueDate, next.Lines[1].LineNumber), Is.EqualTo((BusinessDate.Of(2027, 3, 2), BusinessDate.Of(2027, 3, 2), LineNumber.Of(2))));
    }

    [Test]
    public async Task A_credit_waits_for_another_posting_to_its_account_and_for_none_to_another()
    {
        await OnTheSharedDatabase();
        var (cash, account, another) = (await Cash(), await NewAccount(), await NewAccount());
        Task<AccountPostingOutcome> waits;
        await using (var held = await HeldBalance.AsAPosting(Database, account))
        {
            waits = Credit(account, NzdOf(1m), cash, lockTimeout: Patient);
            await held.UntilWaiting(1, waits);

            await Posted(Credit(another, NzdOf(2m), cash, lockTimeout: Short));
            Assert.That(waits.IsCompleted, Is.False);
        }

        await Posted(waits);
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(1m), 1)));
    }

    [Test]
    public async Task A_credit_that_does_not_get_the_lock_is_to_be_tried_again_later()
    {
        await OnTheSharedDatabase();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());
        await using (await HeldBalance.AsAPosting(Database, account))
        {
            Assert.That(await Credit(account, NzdOf(1m), cash, reference, lockTimeout: Short), Is.EqualTo(new AccountPostingOutcome.TryAgainLater()));
        }

        Assert.That(await Postings.Read(reference, CancellationToken.None), Is.Null);
        Assert.That(await BalanceRow(account), Is.EqualTo(AccountBalance.OfANewAccount(Nzd)));
    }

    [Test]
    public async Task A_close_waits_for_a_credit_in_flight()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        Task<AccountPostingOutcome> credit;
        Task<StartCloseOutcome> start;
        await using (var held = await HeldBalance.AfterThePosting(Database, account))
        {
            credit = Credit(account, NzdOf(1m), cash, lockTimeout: Patient);
            await held.UntilWaiting(1, credit);
            start = Closing(Patient).Start(First, CancellationToken.None);
            await Locks.UntilWaiting(Database, BusinessDateLock.Name, 1);
            Assert.That((credit.IsCompleted, start.IsCompleted), Is.EqualTo((false, false)));
        }

        Assert.That((await Posted(credit)).BookingDate, Is.EqualTo(First));
        Assert.That(await start, Is.EqualTo(new StartCloseOutcome.Started()));
    }

    [Test]
    public async Task The_read_of_an_account_does_not_wait_for_a_credit_in_flight()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        await Posted(Credit(account, NzdOf(100m), cash));
        Task<AccountPostingOutcome> credit;
        await using (var held = await HeldBalance.AfterThePosting(Database, account))
        {
            credit = Credit(account, NzdOf(1m), cash, lockTimeout: Patient);
            await held.UntilWaiting(1, credit);

            Assert.That((await ReadAccount(account, Short))?.Balance, Is.EqualTo(Holds(NzdOf(100m), 1)));
        }

        await Posted(credit);
        Assert.That((await ReadAccount(account))?.Balance, Is.EqualTo(Holds(NzdOf(101m), 2)));
    }

    /// <summary>What an account posting works out itself is not for a caller to give. The one date that it is given is the value date (CL4 R8).</summary>
    [Test]
    public void No_use_case_that_posts_to_an_account_is_given_a_booking_date_a_kind_an_account_id_or_a_line_number()
    {
        var useCases = typeof(AccountPostings).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        var given = useCases.SelectMany(method => method.GetParameters()).ToList();
        var types = given.ConvertAll(parameter => Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType);

        Assert.That(types, Does.Contain(typeof(AccountNumber)));
        Assert.That(types, Has.None.AnyOf(
            typeof(DateOnly), typeof(DateTime), typeof(DateTimeOffset), typeof(PostingKind), typeof(AccountId), typeof(LineNumber), typeof(PostingLine)));
        Assert.That(
            given.Where(parameter => parameter.ParameterType == typeof(BusinessDate?)).Select(parameter => (parameter.Member.Name, parameter.Name)),
            Is.EquivalentTo(useCases.Select(method => (method.Name, "valueDate"))));
    }
}
