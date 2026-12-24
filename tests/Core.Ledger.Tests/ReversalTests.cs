using System.Reflection;
using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R19, and R15 and R16 for it, and CL7 R5: the reversal of a posting.</summary>
public sealed class ReversalTests : PostingFixture
{
    [Test]
    public async Task A_reversal_has_the_lines_of_the_posting_with_the_sides_exchanged()
    {
        await OnTheSharedDatabase();
        var (cash, capital) = (await Cash(), await Capital());
        await Posted(Asked(Debit(cash, 7m), Credit(capital, 7m)));
        var (cashBefore, capitalBefore) = (await Balance(cash), await Balance(capital));
        var asked = Asked(Debit(cash, 100m), Credit(capital, 100m)) with { Narrative = Narrative.Of("Paid in") };
        var first = await Posted(asked);
        var read = (await Postings.Read(first.PostingId, CancellationToken.None))!;
        Clock.Advance(TimeSpan.FromMinutes(1));
        var reversal = Reversal(first.PostingId) with { AskedBy = AskedBy.Of("another"), Narrative = Narrative.Of("Booked wrongly") };

        var reversed = await Reversed(reversal);

        PostingLine[] exchanged = [Credit(cash, 100m), Debit(capital, 100m)];
        var it = (await Postings.Read(reversed.PostingId, CancellationToken.None))!;
        Assert.That(it.Lines, Is.EqualTo(exchanged));
        Assert.That(it with { Lines = exchanged }, Is.EqualTo(new Posting(
            reversed.PostingId, reversal.Reference, PostingKind.Movement, Today, Today, Clock.GetUtcNow(), "another", Narrative.Of("Booked wrongly"), first.PostingId, null, exchanged)));
        Assert.That((await Balance(cash), await Balance(capital)), Is.EqualTo((cashBefore, capitalBefore)));

        var after = (await Postings.Read(first.PostingId, CancellationToken.None))!;
        Assert.That(after.Lines, Is.EqualTo(read.Lines));
        Assert.That(after with { Lines = read.Lines }, Is.EqualTo(read with { ReversedBy = reversed.PostingId }));
    }

    [Test]
    public async Task On_a_later_day_a_reversal_keeps_the_value_date_and_the_balance_of_a_close_stays()
    {
        await InFastForward("NZD");
        var (cash, capital) = (await Cash(), await Capital());
        var first = await Posted(Asked(Debit(cash, 100m), Credit(capital, 100m)));
        await Close(First);
        await Posted(Asked(Debit(cash, 40m), Credit(capital, 40m)));
        await Close(First.AddDays(1));

        var reversed = await Reversed(Reversal(first.PostingId));

        Assert.That((reversed.BookingDate, reversed.ValueDate), Is.EqualTo((First.AddDays(2), First)));
        Assert.That((await Balance(cash, First), await Balance(cash, First.AddDays(1)), await Balance(cash)), Is.EqualTo(("100.00", "140.00", "40.00")));
    }

    [Test]
    public async Task A_posting_in_two_currencies_is_reversed_line_for_line()
    {
        await OnTheSharedDatabase();
        var (cash, capital, cashInUsd, capitalInUsd) = (await Cash(), await Capital(), await Cash(Usd), await Capital(Usd));
        var first = await Posted(Asked(Debit(cash, 100m), Credit(capital, 100m), Credit(cashInUsd, 5m, Usd), Debit(capitalInUsd, 5m, Usd)));

        var reversed = await Reversed(Reversal(first.PostingId));

        Assert.That(
            (await Postings.Read(reversed.PostingId, CancellationToken.None))!.Lines,
            Is.EqualTo(new[] { Credit(cash, 100m), Debit(capital, 100m), Debit(cashInUsd, 5m, Usd), Credit(capitalInUsd, 5m, Usd) }));
    }

    [Test]
    public async Task What_cannot_be_reversed_is_refused_with_its_reason_and_writes_nothing()
    {
        await OnTheSharedDatabase();
        var first = await Posted(await APosting());
        var reversed = await Reversed(Reversal(first.PostingId));

        await IsRefused(new RefusalReason.UnknownPosting(), PostingId.Of(long.MaxValue));
        await IsRefused(new RefusalReason.IsAReversal(), reversed.PostingId);
        await IsRefused(new RefusalReason.AlreadyReversed(reversed.PostingId), first.PostingId);
    }

    [Test]
    public async Task The_same_reversal_again_is_told_the_one_that_exists()
    {
        await InFastForward("NZD");
        var first = await Posted(await APosting());
        await Close(First);
        var asked = Reversal(first.PostingId);
        var again = Again(await Reversed(asked));

        Assert.That(await Reverse(asked), Is.EqualTo(again));
        await Close(First.AddDays(1));
        Assert.That(await Reverse(asked with { AskedBy = AskedBy.Of("another"), Narrative = Narrative.Of("Again") }), Is.EqualTo(again));

        Assert.That((again.BookingDate, again.ValueDate), Is.EqualTo((First.AddDays(1), First)));
    }

    [Test]
    public async Task A_reference_that_a_posting_or_another_reversal_holds_is_refused()
    {
        await OnTheSharedDatabase();
        var asked = await APosting();
        var (first, second) = (await Posted(asked), await Posted(await APosting()));
        var reversal = Reversal(first.PostingId);
        var reversed = await Reversed(reversal);

        Assert.That(await Reverse(reversal with { Reverses = second.PostingId }), Is.EqualTo(Used(reversed)), "another posting to reverse");
        Assert.That(await Reverse(Reversal(second.PostingId) with { Reference = asked.Reference }), Is.EqualTo(Used(first)), "the reference of a posting that is no reversal");
        Assert.That(
            await Post(asked with { Reference = reversal.Reference, Lines = (await Postings.Read(reversed.PostingId, CancellationToken.None))!.Lines }),
            Is.EqualTo(Used(reversed)),
            "a request to post, with the lines of the reversal");
        Assert.That((await Postings.Read(second.PostingId, CancellationToken.None))!.ReversedBy, Is.Null);
    }

    /// <summary>CL7 R5, and so are the tests after it that give a line number.</summary>
    [Test]
    public async Task A_line_that_names_an_account_is_reversed_under_the_line_number_that_is_given_for_its_place()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());
        var first = await Posted(Asked(Debit(cash, 100m), CreditOf(deposits, 100m, 7001, 1)));

        var reversed = await Reversed(Reversal(first.PostingId, (2, 2)));

        Assert.That((await Postings.Read(reversed.PostingId, CancellationToken.None))!.Lines, Is.EqualTo(new[] { Credit(cash, 100m), DebitOf(deposits, 100m, 7001, 2) }));
    }

    [Test]
    public async Task A_posting_whose_lines_name_two_accounts_is_reversed_with_a_number_for_each()
    {
        await InFastForwardWithMadeUpAccounts();
        var deposits = await Deposits();
        var first = await Posted(Asked(DebitOf(deposits, 100m, 7001, 4), CreditOf(deposits, 100m, 7002, 9)));

        var reversed = await Reversed(Reversal(first.PostingId, (1, 5), (2, 10)));

        Assert.That(
            (await Postings.Read(reversed.PostingId, CancellationToken.None))!.Lines,
            Is.EqualTo(new[] { CreditOf(deposits, 100m, 7001, 5), DebitOf(deposits, 100m, 7002, 10) }));
    }

    [Test]
    public async Task Line_numbers_that_are_not_for_the_lines_that_name_an_account_are_a_mistake_of_the_caller()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());
        var one = await Posted(Asked(Debit(cash, 100m), CreditOf(deposits, 100m, 7001, 1)));
        var two = await Posted(Asked(DebitOf(deposits, 100m, 7001, 2), CreditOf(deposits, 100m, 7002, 1)));
        var none = await Posted(await APosting());

        await Throws(Reversal(one.PostingId), "no number");
        await Throws(Reversal(two.PostingId, (2, 2)), "a number for one of two");
        await Throws(Reversal(one.PostingId, (1, 1), (2, 3)), "a number for a line that names no account");
        await Throws(Reversal(one.PostingId, (2, 3), (3, 4)), "a number for a place that is not there");
        await Throws(Reversal(none.PostingId, (1, 1)), "a number for a GL posting");
        Assert.That(() => Reversal(one.PostingId, (0, 1)), NUnit.Framework.Throws.ArgumentException, "a place below 1");

        async Task Throws(ReversalAsked asked, string why)
        {
            Assert.That(() => Reverse(asked), NUnit.Framework.Throws.ArgumentException, why);
            Assert.That(await Row(asked.Reference), Is.Null, why);
        }
    }

    [Test]
    public async Task What_there_is_to_say_of_a_reversal_is_said_whatever_line_numbers_come_with_it()
    {
        await InFastForwardWithMadeUpAccounts();
        var first = await Posted(Asked(Debit(await Cash(), 100m), CreditOf(await Deposits(), 100m, 7001, 1)));
        var asked = Reversal(first.PostingId, (2, 2));
        var reversed = await Reversed(asked);

        Assert.That(await Reverse(Reversal(PostingId.Of(999), (7, 7))), Is.EqualTo(new PostingOutcome.Refused(new RefusalReason.UnknownPosting())));
        Assert.That(await Reverse(Reversal(reversed.PostingId, (7, 7))), Is.EqualTo(new PostingOutcome.Refused(new RefusalReason.IsAReversal())));
        Assert.That(await Reverse(Reversal(first.PostingId, (7, 7))), Is.EqualTo(new PostingOutcome.Refused(new RefusalReason.AlreadyReversed(reversed.PostingId))));
        Assert.That(await Reverse(Reversal(first.PostingId, (2, 3)) with { Reference = asked.Reference }), Is.EqualTo(Again(reversed)), "a line number is no content");
    }

    [Test]
    public async Task A_line_number_that_a_line_of_the_account_has_is_a_fault_and_writes_nothing()
    {
        await InFastForwardWithMadeUpAccounts();
        var first = await Posted(Asked(Debit(await Cash(), 100m), CreditOf(await Deposits(), 100m, 7001, 1)));
        var asked = Reversal(first.PostingId, (2, 1));

        await Assert.CatchAsync<DbUpdateException>(() => Reverse(asked));

        Assert.That(await Row(asked.Reference), Is.Null);
    }

    /// <summary>CL7 R6: every reversal is asked for at Core.Accounts.</summary>
    [Test]
    public void No_use_case_of_the_ledger_reverses()
    {
        var reversing = typeof(PostingEngine).Assembly.GetExportedTypes()
            .Where(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Any(method => method.Name.StartsWith("Reverse", StringComparison.Ordinal)));

        Assert.That(reversing, Is.EqualTo(new[] { typeof(PostingEngine) }));
    }

    [Test]
    public async Task While_the_date_is_closing_a_repeat_is_answered_and_a_new_reversal_is_not_made()
    {
        await InFastForward("NZD");
        var (first, second) = (await Posted(await APosting()), await Posted(await APosting()));
        var asked = Reversal(first.PostingId);
        var reversed = await Reversed(asked);
        await Closing().Start(First, CancellationToken.None);

        Assert.That(await Reverse(Reversal(second.PostingId)), Is.EqualTo(new PostingOutcome.NotTakingBusiness(NotTakingBusinessReason.Closing)));
        Assert.That(await Reverse(asked), Is.EqualTo(Again(reversed)));
    }

    [Test]
    public async Task Of_two_reversals_at_once_of_one_posting_one_is_posted_and_the_other_is_refused()
    {
        await OnTheSharedDatabase();
        var first = await Posted(await APosting());
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => Reverse(Reversal(first.PostingId), meeting), () => Reverse(Reversal(first.PostingId), meeting));

        var posted = outcomes.OfType<PostingOutcome.Posted>().Single();
        Assert.That(outcomes, Is.EquivalentTo(new PostingOutcome[] { posted, new PostingOutcome.Refused(new RefusalReason.AlreadyReversed(posted.PostingId)) }));
    }

    [Test]
    public void Each_line_of_a_reversal_is_at_its_place_on_the_other_side()
    {
        PostingLine[] lines = [Debit(GlAccountNumber.Of("A"), 1m), Credit(GlAccountNumber.Of("B"), 1m), Credit(GlAccountNumber.Of("C"), 2m, Usd), Debit(GlAccountNumber.Of("D"), 2m, Usd)];
        PostingLine[] exchanged = [Credit(GlAccountNumber.Of("A"), 1m), Debit(GlAccountNumber.Of("B"), 1m), Debit(GlAccountNumber.Of("C"), 2m, Usd), Credit(GlAccountNumber.Of("D"), 2m, Usd)];

        Assert.That(Bookkeeping.LinesOfAReversal(lines, None), Is.EqualTo(exchanged));
        Assert.That(Bookkeeping.LinesOfAReversal(exchanged, None), Is.EqualTo(lines));
    }

    [Test]
    public void A_line_of_a_reversal_that_names_an_account_has_the_number_of_its_place()
    {
        var (cash, deposits) = (GlAccountNumber.Of("A"), GlAccountNumber.Of("B"));
        PostingLine[] lines = [CreditOf(deposits, 1m, 7001, 1), Debit(cash, 3m), CreditOf(deposits, 2m, 7002, 5)];

        Assert.That(
            Bookkeeping.LinesOfAReversal(lines, new Dictionary<int, LineNumber> { [1] = LineNumber.Of(2), [3] = LineNumber.Of(6) }),
            Is.EqualTo(new[] { DebitOf(deposits, 1m, 7001, 2), Credit(cash, 3m), DebitOf(deposits, 2m, 7002, 6) }));
        Assert.That(Bookkeeping.LinesOfAReversal(lines, None), Is.Null);
        Assert.That(Bookkeeping.LinesOfAReversal(lines, new Dictionary<int, LineNumber> { [1] = LineNumber.Of(2), [2] = LineNumber.Of(6) }), Is.Null);
    }

    private static readonly Dictionary<int, LineNumber> None = [];

    private static PostingLine DebitOf(GlAccountNumber deposits, decimal amount, long account, long lineNumber) =>
        PostingLine.Of(deposits, Side.Debit, Money.Of(amount, Nzd), AccountId.Of(account), LineNumber.Of(lineNumber));

    private async Task<PostingAsked> APosting() => Asked(Debit(await Cash(), 100m), Credit(await Capital(), 100m));

    private async Task<string> Balance(GlAccountNumber account, BusinessDate? close = null) =>
        ((GlAccountBalanceAnswer.Found)(close is { } date ? await Stood(date, account) : await Stands(account))).Balance.ToString();

    private async Task IsRefused(RefusalReason reason, PostingId posting)
    {
        var asked = Reversal(posting);

        Assert.That(await Reverse(asked), Is.EqualTo(new PostingOutcome.Refused(reason)));

        Assert.That(await Row(asked.Reference), Is.Null, $"{reason}");
    }
}
