using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R20 and R23, and CL4 R5, R6 and R13: the use case of a posting that touches only GL accounts, and what it logs.</summary>
public sealed class GlPostingTests : PostingFixture
{
    [Test]
    public async Task A_GL_posting_is_a_movement_under_the_name_of_who_asks()
    {
        await OnTheSharedDatabase();
        var reference = LedgerFixtures.PostingReference();
        PostingLine[] lines = [Debit(await Cash(), 100m), Credit(await Capital(), 100m)];

        var posted = Posted(await GlPostings().Post(reference, lines, null, Narrative.Of("Paid in"), AskedBy.Of("local"), CancellationToken.None));

        var read = (await Postings.Read(posted.PostingId, CancellationToken.None))!;
        Assert.That((read.Reference, read.Kind, read.AskedBy, read.Narrative), Is.EqualTo((reference, PostingKind.Movement, "local", Narrative.Of("Paid in"))));
        Assert.That(read.Lines, Is.EqualTo(lines));
        Assert.That(Logged(), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Posted {posted.PostingId}, {reference}: a movement of 2 lines, booked on 2030-01-01 with the value date 2030-01-01, which local asked for."),
        }));
    }

    [Test]
    public async Task A_back_dated_GL_posting_is_logged_with_both_of_its_dates_and_changes_nothing_that_was_there()
    {
        await InFastForward("NZD");
        var (cash, capital) = (await Cash(), await Capital());
        var first = Posted(await Post(LedgerFixtures.PostingReference(), Debit(cash, 100m), Credit(capital, 100m)));
        var before = (await Postings.Read(first.PostingId, CancellationToken.None))!;
        await OnDay(3);
        var reference = LedgerFixtures.PostingReference();

        var second = Posted(await Post(reference, Day(1), Debit(cash, 40m), Credit(capital, 40m)));

        Assert.That((second.BookingDate, second.ValueDate), Is.EqualTo((Day(3), Day(1))));
        Assert.That(second.PostingId.Value, Is.GreaterThan(first.PostingId.Value));
        var after = (await Postings.Read(first.PostingId, CancellationToken.None))!;
        Assert.That(after with { Lines = before.Lines }, Is.EqualTo(before));
        Assert.That(after.Lines, Is.EqualTo(before.Lines));
        Assert.That(Logged()[^1], Is.EqualTo(
            (LogLevel.Information, $"Posted {second.PostingId}, {reference}: a movement of 2 lines, booked on 2027-03-03 with the value date 2027-03-01, which local asked for.")));
    }

    /// <summary>ADR 0008 point 38: the balance of a GL account is by booking date alone.</summary>
    [Test]
    public async Task A_back_dated_GL_posting_moves_no_balance_of_a_GL_account_at_an_earlier_close()
    {
        await InFastForward("NZD");
        var (cash, capital) = (await Cash(), await Capital());
        Posted(await Post(LedgerFixtures.PostingReference(), Debit(cash, 100m), Credit(capital, 100m)));
        await OnDay(3);
        var back = Posted(await Post(LedgerFixtures.PostingReference(), Day(1), Debit(cash, 40m), Credit(capital, 40m)));
        Assert.That(back.ValueDate, Is.EqualTo(Day(1)));

        Assert.That((await Balance(null), await Balance(1), await Balance(2)), Is.EqualTo((140m, 100m, 100m)));

        await OnDay(4);
        Assert.That((await Balance(3), await Balance(1)), Is.EqualTo((140m, 100m)));

        async Task<decimal> Balance(int? closed) =>
            ((GlAccountBalanceAnswer.Found)await (closed is { } day ? Stood(Day(day), cash) : Stands(cash))).Balance.Amount;
    }

    [Test]
    public async Task A_GL_posting_that_counts_from_before_the_first_business_date_is_refused_and_logged()
    {
        await InFastForward("NZD");
        var reference = LedgerFixtures.PostingReference();

        var outcome = await Post(reference, Day(0), Debit(await Cash(), 1m), Credit(await Capital(), 1m));

        Assert.That(outcome, Is.EqualTo(new GlPostingOutcome.Answered(new PostingOutcome.Refused(new RefusalReason.ValueDateBeforeFirstBusinessDate(Day(1))))));
        Assert.That(Logged(), Is.EqualTo(new[] { (LogLevel.Information, $"Refused {reference}: valueDateBeforeFirstBusinessDate.") }));
    }

    [Test]
    public async Task A_GL_posting_that_is_asked_for_again_is_told_so_and_logged_once()
    {
        await OnTheSharedDatabase();
        var reference = LedgerFixtures.PostingReference();
        PostingLine[] lines = [Debit(await Cash(), 100m), Credit(await Capital(), 100m)];
        var posted = Posted(await Post(reference, lines));

        Assert.That(await Post(reference, lines), Is.EqualTo(new GlPostingOutcome.Answered(Again(posted))));

        Assert.That(Log.Entries, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_line_against_a_GL_account_that_accounts_stand_under_is_refused_and_logged()
    {
        await OnTheSharedDatabase();
        var reference = LedgerFixtures.PostingReference();

        var outcome = await Post(reference, Debit(await Cash(), 100m), Credit(await Deposits(), 100m));

        Assert.That(outcome, Is.EqualTo(new GlPostingOutcome.Answered(new PostingOutcome.Refused(new RefusalReason.MissingAccount(2)))));
        Assert.That(Logged(), Is.EqualTo(new[] { (LogLevel.Information, $"Refused {reference}: missingAccount.") }));
    }

    [Test]
    public async Task A_reference_that_is_used_with_other_content_is_logged_as_a_warning()
    {
        await OnTheSharedDatabase();
        var reference = LedgerFixtures.PostingReference();
        var (cash, capital) = (await Cash(), await Capital());
        var posted = Posted(await Post(reference, Debit(cash, 100m), Credit(capital, 100m)));

        Assert.That(await Post(reference, Debit(cash, 1m), Credit(capital, 1m)), Is.EqualTo(new GlPostingOutcome.Answered(Used(posted))));

        Assert.That(Logged()[1..], Is.EqualTo(new[] { (LogLevel.Warning, $"Refused {reference}: referenceUsed.") }));
    }

    [Test]
    public async Task While_the_core_is_not_taking_business_a_GL_posting_is_to_be_tried_again_later()
    {
        await InFastForward("NZD");
        var (cash, capital) = (await Cash(), await Capital());
        Posted(await Post(LedgerFixtures.PostingReference(), Debit(cash, 1m), Credit(capital, 1m)));
        await Closing().Start(First, CancellationToken.None);

        Assert.That(await Post(LedgerFixtures.PostingReference(), Debit(cash, 1m), Credit(capital, 1m)), Is.EqualTo(new GlPostingOutcome.TryAgainLater()));

        Assert.That(Log.Entries, Has.Count.EqualTo(1), "only the posting that was made is logged");
    }

    /// <summary>Another transaction holds the reference and does not end, so what the use case writes is rolled back at each of its tries.</summary>
    [Test]
    public async Task A_GL_posting_that_is_rolled_back_is_to_be_tried_again_later_and_logs_nothing()
    {
        await InFastForward("NZD");
        PostingLine[] lines = [Debit(await Cash(), 1m), Credit(await Capital(), 1m)];
        var asked = Asked(lines);
        await using var held = new HeldUseCase<PostingOutcome>(Transactions(), (transaction, token) => Engine().Post(transaction, asked, token));
        await held.Gave();

        var outcome = await GlPostings(Short).Post(asked.Reference, lines, null, null, AskedBy.Of("local"), CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new GlPostingOutcome.TryAgainLater()));
        Assert.That(Log.Entries, Is.Empty);
    }

    [Test]
    public void A_line_that_names_an_account_is_a_mistake_of_the_caller() =>
        Assert.That(
            () => new GlPostings(new Platform.ModuleTransactions("none"), Engine(), Log).Post(
                LedgerFixtures.PostingReference(), [CreditOf(GlAccountNumber.Of("A"), 1m, 7001, 1)], null, null, AskedBy.Of("local"), CancellationToken.None),
            Throws.ArgumentException);

    [Test]
    public async Task No_entry_holds_a_connection_string()
    {
        await OnTheSharedDatabase();
        Posted(await Post(LedgerFixtures.PostingReference(), Debit(await Cash(), 1m), Credit(await Capital(), 1m)));
        await Post(LedgerFixtures.PostingReference());

        Assert.That(Log.Entries.Select(entry => entry.Message).ToList(), Has.Count.EqualTo(2).And.None.Contains("Password").And.None.Contains("Server="));
    }

    private ListLogger<GlPostings> Log { get; } = new();

    private GlPostings GlPostings(TimeSpan? lockTimeout = null) => new(Transactions(lockTimeout), Engine(), Log);

    private Task<GlPostingOutcome> Post(PostingReference reference, params PostingLine[] lines) => Post(reference, null, lines);

    private Task<GlPostingOutcome> Post(PostingReference reference, BusinessDate? valueDate, params PostingLine[] lines) =>
        GlPostings().Post(reference, lines, valueDate, null, AskedBy.Of("local"), CancellationToken.None);

    private static PostingOutcome.Posted Posted(GlPostingOutcome outcome)
    {
        Assert.That(outcome, Is.InstanceOf<GlPostingOutcome.Answered>().With.Property("Outcome").InstanceOf<PostingOutcome.Posted>());
        return (PostingOutcome.Posted)((GlPostingOutcome.Answered)outcome).Outcome;
    }

    private (LogLevel Level, string Message)[] Logged() => [.. Log.Entries.Select(entry => (entry.Level, entry.Message))];
}
