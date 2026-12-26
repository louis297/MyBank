using System.Reflection;
using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R13, R14, R17 and R18: the operation that records a posting whole or not at all.</summary>
public sealed class PostingTests : PostingFixture
{
    [Test]
    public async Task A_posting_is_written_with_its_lines_in_the_order_that_was_given()
    {
        await OnTheSharedDatabase();
        var (cash, capital) = (await Cash(), await Capital());
        var asked = Asked(Debit(cash, 100m), Credit(capital, 100m)) with { Narrative = Narrative.Of("Paid in") };

        var posted = await Posted(asked);

        Assert.That((posted.BookingDate, posted.ValueDate), Is.EqualTo((Today, Today)));
        var row = (await Row(asked.Reference))!;
        Assert.That(row.PostingId, Is.EqualTo(posted.PostingId.Value));
        Assert.That(
            (row.PostingKind, row.BookingDate, row.ValueDate, row.RecordedAt, row.AskedBy, row.Narrative, row.ReversesPostingId),
            Is.EqualTo((PostingKind.Movement, Today, Today, Afternoon, "local", (string?)"Paid in", (long?)null)));
        var lines = await LineRows(posted.PostingId);
        Assert.That(
            lines.Select(line => (line.Place, line.Side, line.Amount, line.HasSubledger, line.AccountId, line.LineNumber)),
            Is.EqualTo(new[] { (1, Side.Debit, Money.Of(100m, Nzd), false, (long?)null, (long?)null), (2, Side.Credit, Money.Of(100m, Nzd), false, null, null) }));
        Assert.That((await LinesAgainst(cash), await LinesAgainst(capital)), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task A_posting_with_no_narrative_holds_none()
    {
        await OnTheSharedDatabase();
        var asked = Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m));

        await Posted(asked);

        Assert.That((await Row(asked.Reference))!.Narrative, Is.Null);
    }

    /// <summary>PE2 R14 and PE4 R6: the engine decides nothing by a kind, and the database holds its word.</summary>
    [TestCase("movement")]
    [TestCase("accrual")]
    [TestCase("interest")]
    [TestCase("tax")]
    public async Task A_posting_has_the_kind_that_its_caller_gives(string word)
    {
        await OnTheSharedDatabase();
        PostingKind kind = default;
        Assert.That(() => kind = StoreWords.PostingKindOf(word), Throws.Nothing);
        var asked = Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m)) with { Kind = kind };

        Assert.That((await Posted(asked)).Kind, Is.EqualTo(kind));

        Assert.That(
            await Statements.Scalar(Database.Core, $"SELECT PostingKind FROM core.Posting WHERE PostingReference = N'{asked.Reference}'"), Is.EqualTo(word));
    }

    [Test]
    public async Task Any_number_of_lines_that_balance_in_each_currency_is_posted()
    {
        await OnTheSharedDatabase();
        var (cash, capital) = (await Cash(), await Capital());
        var (cashInUsd, capitalInUsd) = (await Cash(Usd), await Capital(Usd));

        var three = await Posted(Asked(Debit(cash, 100m), Credit(capital, 60m), Credit(capital, 40m)));
        var four = await Posted(Asked(Debit(cash, 100m), Credit(capital, 100m), Debit(cashInUsd, 5m, Usd), Credit(capitalInUsd, 5m, Usd)));

        Assert.That((await LineRows(three.PostingId)).Select(line => line.Amount.ToLogText()), Is.EqualTo(new[] { "100.00 NZD", "60.00 NZD", "40.00 NZD" }));
        Assert.That((await LineRows(four.PostingId)).Select(line => line.Amount.ToLogText()), Is.EqualTo(new[] { "100.00 NZD", "100.00 NZD", "5.00 USD", "5.00 USD" }));
    }

    [Test]
    public async Task An_amount_is_held_with_the_decimal_places_of_its_currency()
    {
        await OnTheSharedDatabase();

        var inJpy = await Posted(Asked(Debit(await Cash(Jpy), 100m, Jpy), Credit(await Capital(Jpy), 100m, Jpy)));
        var inKwd = await Posted(Asked(Debit(await Cash(Kwd), 1.005m, Kwd), Credit(await Capital(Kwd), 1.005m, Kwd)));

        Assert.That((await LineRows(inJpy.PostingId)).Select(line => line.Amount.ToLogText()), Is.All.EqualTo("100 JPY"));
        Assert.That((await LineRows(inKwd.PostingId)).Select(line => line.Amount.ToLogText()), Is.All.EqualTo("1.005 KWD"));
    }

    [Test]
    public async Task A_posting_that_breaks_a_rule_of_bookkeeping_is_refused_with_its_reason_and_writes_nothing()
    {
        await OnTheSharedDatabase();
        var (cash, capital, deposits, cashInUsd) = (await Cash(), await Capital(), await Deposits(), await Cash(Usd));
        var unknown = LedgerFixtures.GlAccountNumber();
        var before = await LinesAgainst(cash);

        await IsRefused(new RefusalReason.TooFewLines());
        await IsRefused(new RefusalReason.TooFewLines(), Debit(cash, 100m));
        await IsRefused(new RefusalReason.Unbalanced([Nzd]), Debit(cash, 100m), Credit(capital, 99.99m));
        await IsRefused(new RefusalReason.Unbalanced([Nzd, Usd]), Debit(cash, 100m), Credit(cashInUsd, 100m, Usd));
        await IsRefused(new RefusalReason.UnknownGlAccount(2, unknown), Debit(cash, 100m), Credit(unknown, 100m));
        await IsRefused(new RefusalReason.WrongCurrency(1, Nzd), Debit(cash, 100m, Usd), Credit(capital, 100m, Usd));
        await IsRefused(new RefusalReason.MissingAccount(2), Debit(cash, 100m), Credit(deposits, 100m));
        await IsRefused(
            new RefusalReason.UnexpectedAccount(1), PostingLine.Of(cash, Side.Debit, Money.Of(100m, Nzd), AccountId.Of(7001), LineNumber.Of(1)), Credit(capital, 100m));

        Assert.That((before, await LinesAgainst(cash), await LinesAgainst(capital)), Is.EqualTo((0, 0, 0)));
    }

    [Test]
    public async Task The_first_reason_that_holds_is_the_answer()
    {
        await OnTheSharedDatabase();
        var (cash, unknown) = (await Cash(), LedgerFixtures.GlAccountNumber());

        await IsRefused(new RefusalReason.TooFewLines(), Debit(unknown, 100m));
        await IsRefused(new RefusalReason.Unbalanced([Nzd]), Debit(cash, 100m), Credit(unknown, 99m));
        await IsRefused(new RefusalReason.WrongCurrency(1, Nzd), Debit(cash, 100m, Usd), Credit(unknown, 100m, Usd));
        await IsRefused(new RefusalReason.UnknownGlAccount(1, unknown), Debit(unknown, 100m, Usd), Credit(cash, 100m, Usd));
    }

    [Test]
    public async Task A_refusal_uses_no_reference_up()
    {
        await OnTheSharedDatabase();
        var (cash, capital, unknown) = (await Cash(), await Capital(), LedgerFixtures.GlAccountNumber());
        var wrong = Asked(Debit(cash, 100m), Credit(unknown, 100m));
        Assert.That(await Post(wrong), Is.EqualTo(new PostingOutcome.Refused(new RefusalReason.UnknownGlAccount(2, unknown))));

        await Posted(wrong with { Lines = [Debit(cash, 100m), Credit(capital, 100m)] });
    }

    [Test]
    public async Task While_the_date_is_closing_nothing_is_posted()
    {
        await InFastForward("NZD");
        var asked = Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m));
        await Closing().Start(First, CancellationToken.None);

        Assert.That(await Post(asked), Is.EqualTo(new PostingOutcome.NotTakingBusiness(NotTakingBusinessReason.Closing)));

        Assert.That(await Row(asked.Reference), Is.Null);
    }

    [Test]
    public async Task With_no_first_business_date_nothing_is_posted()
    {
        await Empty();
        var asked = Asked(Debit(LedgerFixtures.GlAccountNumber(), 1m), Credit(LedgerFixtures.GlAccountNumber(), 1m));

        Assert.That(await Post(asked), Is.EqualTo(new PostingOutcome.NotTakingBusiness(NotTakingBusinessReason.NoBusinessDate)));
    }

    [Test]
    public async Task On_the_real_calendar_nothing_is_posted_once_the_date_is_due()
    {
        await OnTheRealCalendar("NZD");
        var (cash, capital) = (await Cash(), await Capital());
        await Posted(Asked(Debit(cash, 1m), Credit(capital, 1m)));
        // Midnight in Auckland, on the first of March of 2027.
        Clock.SetUtcNow(new DateTimeOffset(2027, 3, 1, 11, 0, 0, TimeSpan.Zero));

        Assert.That(await Post(Asked(Debit(cash, 1m), Credit(capital, 1m))), Is.EqualTo(new PostingOutcome.NotTakingBusiness(NotTakingBusinessReason.Due)));

        Assert.That(await LinesAgainst(cash), Is.EqualTo(1));
    }

    [Test]
    public async Task A_posting_is_booked_on_the_business_date_as_it_moves()
    {
        await InFastForward("NZD");
        var (cash, capital) = (await Cash(), await Capital());

        var first = await Posted(Asked(Debit(cash, 1m), Credit(capital, 1m)));
        await Close(First);
        var second = await Posted(Asked(Debit(cash, 1m), Credit(capital, 1m)));

        Assert.That((first.BookingDate, first.ValueDate), Is.EqualTo((First, First)));
        Assert.That((second.BookingDate, second.ValueDate), Is.EqualTo((First.AddDays(1), First.AddDays(1))));
    }

    [Test]
    public async Task Nothing_stays_of_a_use_case_that_posts_and_then_fails()
    {
        await OnTheSharedDatabase();
        var asked = Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m));

        await Assert.ThrowsAsync<FormatException>(() => Transactions().RecordOnce<bool>(
            async (transaction, token) =>
            {
                Assert.That(await Engine().Post(transaction, asked, token), Is.InstanceOf<PostingOutcome.Posted>());
                throw new FormatException("its own");
            },
            CancellationToken.None));

        Assert.That(await Row(asked.Reference), Is.Null);
        await Posted(asked);
    }

    [Test]
    public async Task Postings_do_not_wait_for_each_other()
    {
        await OnTheSharedDatabase();
        var (cash, capital) = (await Cash(), await Capital());
        var (one, other) = (Asked(Debit(cash, 1m), Credit(capital, 1m)), Asked(Debit(cash, 2m), Credit(capital, 2m)));

        await using (var first = Held(one))
        await using (var second = Held(other))
        {
            // Each has posted while the other is open.
            Assert.That(await first.Gave(), Is.InstanceOf<PostingOutcome.Posted>());
            Assert.That(await second.Gave(), Is.InstanceOf<PostingOutcome.Posted>());
            await first.End();
            await second.End();
        }

        Assert.That(await LinesAgainst(cash), Is.EqualTo(2));
    }

    [Test]
    public async Task A_close_waits_for_a_posting_in_flight_and_a_posting_that_comes_meanwhile_is_not_made()
    {
        await InFastForward("NZD");
        var (cash, capital) = (await Cash(), await Capital());
        var (inFlight, late) = (Asked(Debit(cash, 1m), Credit(capital, 1m)), Asked(Debit(cash, 2m), Credit(capital, 2m)));
        var patient = TimeSpan.FromSeconds(30);
        await using var held = Held(inFlight);
        await held.Gave();

        var start = Closing(patient).Start(First, CancellationToken.None);
        await Locks.UntilWaiting(Database, BusinessDateLock.Name, 1);
        var meanwhile = Transactions(patient).RecordOnce((transaction, token) => Engine().Post(transaction, late, token), CancellationToken.None);
        await Locks.UntilWaiting(Database, BusinessDateLock.Name, 2);
        await held.End();

        Assert.That(await start, Is.InstanceOf<StartCloseOutcome.Started>());
        Assert.That((await Row(inFlight.Reference))!.BookingDate, Is.EqualTo(First));
        Assert.That(Done(await meanwhile), Is.EqualTo(new PostingOutcome.NotTakingBusiness(NotTakingBusinessReason.Closing)));
        Assert.That(await Row(late.Reference), Is.Null);
    }

    /// <summary>The engine takes the date again, in the transaction that holds its lock, though a close waits for the lock behind it.</summary>
    [Test]
    public async Task A_use_case_that_took_the_business_date_itself_posts_at_once()
    {
        await InFastForward("NZD");
        var asked = Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m));
        Task<StartCloseOutcome>? start = null;

        var outcome = await Transactions().RecordOnce(
            async (transaction, token) =>
            {
                Assert.That(await Taking.Take(transaction, token), Is.EqualTo(new TakeBusinessDateOutcome.Taken(First, First)));
                start = Closing(TimeSpan.FromSeconds(30)).Start(First, CancellationToken.None);
                await Locks.UntilWaiting(Database, BusinessDateLock.Name, 1);
                return await Engine().Post(transaction, asked, token);
            },
            CancellationToken.None);

        Assert.That(Done(outcome), Is.InstanceOf<PostingOutcome.Posted>());
        Assert.That(await start!, Is.InstanceOf<StartCloseOutcome.Started>());
    }

    [Test]
    public async Task A_line_that_names_an_account_is_written_with_the_account_and_the_line_number_that_it_is_given()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());

        var posted = await Posted(Asked(Debit(cash, 100m), CreditOf(deposits, 100m, 7001, 1)));

        Assert.That(
            (await LineRows(posted.PostingId)).Select(line => (line.HasSubledger, line.AccountId, line.LineNumber)),
            Is.EqualTo(new[] { (false, (long?)null, (long?)null), (true, 7001, 1) }));

        var again = Asked(Debit(cash, 50m), CreditOf(deposits, 50m, 7001, 1));
        await Assert.CatchAsync<DbUpdateException>(() => Post(again));
        Assert.That(await Row(again.Reference), Is.Null);
        await Posted(again with { Lines = [Debit(cash, 50m), CreditOf(deposits, 50m, 7001, 2)] });
    }

    /// <summary>
    /// ADR 0003 point 22 and CL4 R2: a caller says from which day a posting counts, and never on which it is booked. A posting for a close is
    /// given the date that the run is closing, which the engine holds against the business date (PE3 R6).
    /// </summary>
    [Test]
    public void The_engine_is_given_one_date_with_a_posting_its_value_date_and_none_with_a_reversal()
    {
        var given = typeof(PostingEngine).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(method => method.GetParameters().Select(parameter => (Operation: method.Name, parameter.Name, Type: parameter.ParameterType)))
            .ToList();

        Assert.That(given.Select(its => its.Type), Does.Contain(typeof(PostingAsked)).And.Contain(typeof(ReversalAsked)));
        Assert.That(
            given.Where(its => IsADate(its.Type)).Select(its => (its.Operation, its.Name)),
            Is.EqualTo(new[] { (nameof(PostingEngine.PostForTheClose), "closing") }));
        Assert.That(DatesOf(typeof(PostingAsked)), Is.EqualTo(new[] { nameof(PostingAsked.ValueDate) }));
        Assert.That(DatesOf(typeof(ReversalAsked)), Is.Empty);

        static IEnumerable<string> DatesOf(Type asked) => asked.GetProperties().Where(property => IsADate(property.PropertyType)).Select(property => property.Name);
        static bool IsADate(Type type) =>
            new[] { typeof(BusinessDate), typeof(DateOnly), typeof(DateTime), typeof(DateTimeOffset) }.Contains(Nullable.GetUnderlyingType(type) ?? type);
    }

    private HeldUseCase<PostingOutcome> Held(PostingAsked asked) =>
        new(Transactions(TimeSpan.FromSeconds(30)), (transaction, token) => Engine().Post(transaction, asked, token));

    private async Task IsRefused(RefusalReason reason, params PostingLine[] lines)
    {
        var asked = Asked(lines);

        Assert.That(await Post(asked), Is.EqualTo(new PostingOutcome.Refused(reason)));

        Assert.That(await Row(asked.Reference), Is.Null, $"{reason}");
    }
}
