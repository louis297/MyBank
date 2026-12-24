using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R20 and R23: the two use cases of a posting that touches only GL accounts, and what they log.</summary>
public sealed class GlPostingTests : PostingFixture
{
    [Test]
    public async Task A_GL_posting_is_a_movement_under_the_name_of_who_asks()
    {
        await OnTheSharedDatabase();
        var reference = LedgerFixtures.PostingReference();
        PostingLine[] lines = [Debit(await Cash(), 100m), Credit(await Capital(), 100m)];

        var posted = Posted(await GlPostings().Post(reference, lines, Narrative.Of("Paid in"), AskedBy.Of("local"), CancellationToken.None));

        var read = (await Postings.Read(posted.PostingId, CancellationToken.None))!;
        Assert.That((read.Reference, read.Kind, read.AskedBy, read.Narrative), Is.EqualTo((reference, PostingKind.Movement, "local", Narrative.Of("Paid in"))));
        Assert.That(read.Lines, Is.EqualTo(lines));
        Assert.That(Logged(), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Posted {posted.PostingId}, {reference}: a movement of 2 lines, booked on 2030-01-01, which local asked for."),
        }));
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
    public async Task A_GL_reversal_reverses_and_its_entry_names_both_postings()
    {
        await OnTheSharedDatabase();
        var posted = Posted(await Post(LedgerFixtures.PostingReference(), Debit(await Cash(), 100m), Credit(await Capital(), 100m)));
        var reference = LedgerFixtures.PostingReference();

        var reversed = Posted(await GlPostings().Reverse(reference, posted.PostingId, Narrative.Of("Booked wrongly"), AskedBy.Of("another"), CancellationToken.None));

        var read = (await Postings.Read(reversed.PostingId, CancellationToken.None))!;
        Assert.That((read.Reverses, read.AskedBy, read.Narrative), Is.EqualTo((posted.PostingId, "another", Narrative.Of("Booked wrongly"))));
        Assert.That(Logged()[1..], Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Posted {reversed.PostingId}, {reference}, the reversal of {posted.PostingId}: a movement of 2 lines, booked on 2030-01-01, which another asked for."),
        }));
    }

    [Test]
    public async Task A_reversal_that_is_refused_is_logged()
    {
        await OnTheSharedDatabase();
        var reference = LedgerFixtures.PostingReference();

        var outcome = await Reverse(reference, PostingId.Of(long.MaxValue));

        Assert.That(outcome, Is.EqualTo(new GlPostingOutcome.Answered(new PostingOutcome.Refused(new RefusalReason.UnknownPosting()))));
        Assert.That(Logged(), Is.EqualTo(new[] { (LogLevel.Information, $"Refused {reference}: unknownPosting.") }));
    }

    [Test]
    public async Task While_the_core_is_not_taking_business_each_is_to_be_tried_again_later()
    {
        await InFastForward("NZD");
        var (cash, capital) = (await Cash(), await Capital());
        var posted = Posted(await Post(LedgerFixtures.PostingReference(), Debit(cash, 1m), Credit(capital, 1m)));
        await Closing().Start(First, CancellationToken.None);

        Assert.That(await Post(LedgerFixtures.PostingReference(), Debit(cash, 1m), Credit(capital, 1m)), Is.EqualTo(new GlPostingOutcome.TryAgainLater()));
        Assert.That(await Reverse(LedgerFixtures.PostingReference(), posted.PostingId), Is.EqualTo(new GlPostingOutcome.TryAgainLater()));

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

        var outcome = await GlPostings(Short).Post(asked.Reference, lines, null, AskedBy.Of("local"), CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new GlPostingOutcome.TryAgainLater()));
        Assert.That(Log.Entries, Is.Empty);
    }

    [Test]
    public void A_line_that_names_an_account_is_a_mistake_of_the_caller() =>
        Assert.That(
            () => new GlPostings(new Platform.ModuleTransactions("none"), Engine(), Log).Post(
                LedgerFixtures.PostingReference(), [CreditOf(GlAccountNumber.Of("A"), 1m, 7001, 1)], null, AskedBy.Of("local"), CancellationToken.None),
            Throws.ArgumentException);

    [Test]
    public async Task No_entry_holds_a_connection_string()
    {
        await OnTheSharedDatabase();
        var posted = Posted(await Post(LedgerFixtures.PostingReference(), Debit(await Cash(), 1m), Credit(await Capital(), 1m)));
        await Reverse(LedgerFixtures.PostingReference(), posted.PostingId);

        Assert.That(Log.Entries.Select(entry => entry.Message).ToList(), Has.Count.EqualTo(2).And.None.Contains("Password").And.None.Contains("Server="));
    }

    private ListLogger<GlPostings> Log { get; } = new();

    private GlPostings GlPostings(TimeSpan? lockTimeout = null) => new(Transactions(lockTimeout), Engine(), Log);

    private Task<GlPostingOutcome> Post(PostingReference reference, params PostingLine[] lines) =>
        GlPostings().Post(reference, lines, null, AskedBy.Of("local"), CancellationToken.None);

    private Task<GlPostingOutcome> Reverse(PostingReference reference, PostingId posting) =>
        GlPostings().Reverse(reference, posting, null, AskedBy.Of("local"), CancellationToken.None);

    private static PostingOutcome.Posted Posted(GlPostingOutcome outcome)
    {
        Assert.That(outcome, Is.InstanceOf<GlPostingOutcome.Answered>().With.Property("Outcome").InstanceOf<PostingOutcome.Posted>());
        return (PostingOutcome.Posted)((GlPostingOutcome.Answered)outcome).Outcome;
    }

    private (LogLevel Level, string Message)[] Logged() => [.. Log.Entries.Select(entry => (entry.Level, entry.Message))];
}
