using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R15, R16 and R18, and CL4 R4: a request under a posting reference that a posting holds, and two at once under one.</summary>
public sealed class RepeatTests : PostingFixture
{
    [Test]
    public async Task The_same_again_is_told_the_posting_that_exists()
    {
        await OnTheSharedDatabase();
        var (cash, capital) = (await Cash(), await Capital());
        var asked = Asked(Debit(cash, 100m), Credit(capital, 100m));
        var first = Again(await Posted(asked));

        Assert.That(await Post(asked), Is.EqualTo(first));
        Assert.That(await Post(asked with { AskedBy = AskedBy.Of("another"), Narrative = Narrative.Of("Again") }), Is.EqualTo(first));

        Assert.That(await LinesAgainst(cash), Is.EqualTo(1));
        Assert.That((await Row(asked.Reference))!.AskedBy, Is.EqualTo("local"));
    }

    [Test]
    public async Task On_a_later_day_it_is_told_the_dates_of_the_first()
    {
        await InFastForward("NZD");
        var asked = Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m));
        var first = Again(await Posted(asked));
        await Close(First);

        Assert.That(await Post(asked), Is.EqualTo(first));
        Assert.That(first.BookingDate, Is.EqualTo(First));
    }

    [Test]
    public async Task Other_content_under_the_reference_is_refused_and_changes_nothing()
    {
        await OnTheSharedDatabase();
        var (cash, capital, other) = (await Cash(), await Capital(), await Cash());
        var asked = Asked(Debit(cash, 100m), Credit(capital, 100m));
        var used = Used(await Posted(asked));

        PostingLine[][] others =
        [
            [Debit(cash, 101m), Credit(capital, 101m)],
            [Credit(cash, 100m), Debit(capital, 100m)],
            [Debit(other, 100m), Credit(capital, 100m)],
            [Debit(cash, 100m), Credit(capital, 60m), Credit(capital, 40m)],
            [Credit(capital, 100m), Debit(cash, 100m)],
        ];
        foreach (var lines in others)
        {
            Assert.That(await Post(asked with { Lines = lines }), Is.EqualTo(used), string.Join(" | ", lines.AsEnumerable()));
        }

        Assert.That((await LinesAgainst(cash), await LinesAgainst(capital), await LinesAgainst(other)), Is.EqualTo((1, 1, 0)));
    }

    [Test]
    public async Task A_reference_that_is_used_is_told_before_anything_else_is_wrong()
    {
        await OnTheSharedDatabase();
        var (cash, capital) = (await Cash(), await Capital());
        var asked = Asked(Debit(cash, 100m), Credit(capital, 100m));
        var used = Used(await Posted(asked));

        Assert.That(await Post(asked with { Lines = [Debit(cash, 100m), Credit(capital, 99m)] }), Is.EqualTo(used));
        Assert.That(await Post(asked with { Lines = [] }), Is.EqualTo(used));
    }

    [Test]
    public async Task While_the_date_is_closing_a_repeat_is_answered_and_a_new_posting_is_not_made()
    {
        await InFastForward("NZD");
        var (cash, capital) = (await Cash(), await Capital());
        var asked = Asked(Debit(cash, 100m), Credit(capital, 100m));
        var posted = await Posted(asked);
        await Closing().Start(First, CancellationToken.None);

        Assert.That(await Post(asked), Is.EqualTo(Again(posted)));
        Assert.That(await Post(asked with { Lines = [Debit(cash, 1m), Credit(capital, 1m)] }), Is.EqualTo(Used(posted)));
        Assert.That(
            await Post(asked with { Reference = LedgerFixtures.PostingReference() }), Is.EqualTo(new PostingOutcome.NotTakingBusiness(NotTakingBusinessReason.Closing)));
    }

    [Test]
    public async Task Of_two_at_once_with_one_content_one_is_posted_and_the_other_is_told_so()
    {
        await OnTheSharedDatabase();
        var cash = await Cash();
        var asked = Asked(Debit(cash, 100m), Credit(await Capital(), 100m));
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => Post(asked, meeting), () => Post(asked, meeting));

        var posted = outcomes.OfType<PostingOutcome.Posted>().Single();
        Assert.That(outcomes, Is.EquivalentTo(new PostingOutcome[] { posted, Again(posted) }));
        Assert.That(await LinesAgainst(cash), Is.EqualTo(1));
    }

    [Test]
    public async Task Of_two_at_once_with_two_contents_one_is_posted_and_the_other_is_refused()
    {
        await OnTheSharedDatabase();
        var (cash, capital) = (await Cash(), await Capital());
        var one = Asked(Debit(cash, 100m), Credit(capital, 100m));
        var other = one with { Lines = [Debit(cash, 200m), Credit(capital, 200m)] };
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => Post(one, meeting), () => Post(other, meeting));

        var posted = outcomes.OfType<PostingOutcome.Posted>().Single();
        Assert.That(outcomes, Is.EquivalentTo(new PostingOutcome[] { posted, Used(posted) }));
        Assert.That((await LineRows(posted.PostingId)).Select(line => line.Amount), Is.All.EqualTo(Money.Of(ReferenceEquals(outcomes[0], posted) ? 100m : 200m, Nzd)));
    }

    [Test]
    public async Task A_line_number_is_no_content_and_an_account_is()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());
        var asked = Asked(Debit(cash, 100m), CreditOf(deposits, 100m, 7001, 1));
        var posted = await Posted(asked);

        Assert.That(await Post(asked with { Lines = [Debit(cash, 100m), CreditOf(deposits, 100m, 7001, 2)] }), Is.EqualTo(Again(posted)));
        Assert.That(await Post(asked with { Lines = [Debit(cash, 100m), CreditOf(deposits, 100m, 7002, 1)] }), Is.EqualTo(Used(posted)));
    }

    /// <summary>CL4 R4: asked with this value date or with none, against a posting that was booked and counts from these days.</summary>
    [TestCase(2, 4, 2, true)]
    [TestCase(3, 4, 2, false)]
    [TestCase(null, 4, 2, false)]
    [TestCase(null, 1, 1, true)]
    [TestCase(1, 1, 1, true)]
    [TestCase(2, 1, 1, false)]
    public void The_value_date_is_content_and_none_is_that_of_the_booking_date(int? asked, int booked, int counts, bool isSame)
    {
        PostingLine[] lines = [Debit(GlAccountNumber.Of("1010"), 1m), Credit(GlAccountNumber.Of("3010"), 1m)];
        var request = Asked(lines) with { ValueDate = asked is { } day ? Day(day) : null };

        Assert.That(Bookkeeping.IsSameContent(request, PostingKind.Movement, Day(booked), Day(counts), lines), Is.EqualTo(isSame));
        Assert.That(Bookkeeping.IsSameContent(request, PostingKind.Movement, Day(booked), Day(counts), [lines[1], lines[0]]), Is.False);
    }

    [Test]
    public async Task A_back_dated_posting_is_told_again_only_to_a_request_with_its_value_date()
    {
        await InFastForward("NZD");
        var (cash, capital) = (await Cash(), await Capital());
        await OnDay(4);
        var asked = Asked(Debit(cash, 1m), Credit(capital, 1m)) with { ValueDate = Day(2) };
        var posted = await Posted(asked);

        Assert.That(await Post(asked), Is.EqualTo(Again(posted)));
        Assert.That(await Post(asked with { ValueDate = Day(3) }), Is.EqualTo(Used(posted)));
        Assert.That(await Post(asked with { ValueDate = null }), Is.EqualTo(Used(posted)));
        Assert.That(await Post(asked with { ValueDate = Day(9) }), Is.EqualTo(Used(posted)), "the reference is looked at before the value date");

        Assert.That(await LinesAgainst(cash), Is.EqualTo(1));
    }

    [Test]
    public async Task A_posting_with_no_value_date_is_told_again_on_a_later_day_to_a_request_with_none_or_with_its_booking_date()
    {
        await InFastForward("NZD");
        var asked = Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m));
        var posted = await Posted(asked);
        await OnDay(2);

        Assert.That(await Post(asked), Is.EqualTo(Again(posted)));
        Assert.That(await Post(asked with { ValueDate = Day(1) }), Is.EqualTo(Again(posted)));
        Assert.That(await Post(asked with { ValueDate = Day(2) }), Is.EqualTo(Used(posted)));

        var dated = asked with { Reference = LedgerFixtures.PostingReference(), ValueDate = Day(2) };
        var second = await Posted(dated);
        Assert.That(await Post(dated with { ValueDate = null }), Is.EqualTo(Again(second)));
    }

    [Test]
    public async Task While_the_date_is_closing_a_repeat_is_still_told_by_its_value_date()
    {
        await InFastForward("NZD");
        var asked = Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m)) with { ValueDate = Day(1) };
        var posted = await Posted(asked);
        await Closing().Start(First, CancellationToken.None);

        Assert.That(await Post(asked), Is.EqualTo(Again(posted)));
        Assert.That(await Post(asked with { ValueDate = Day(2) }), Is.EqualTo(Used(posted)));
    }

    [Test]
    public async Task Of_two_at_once_with_two_value_dates_one_is_posted_and_the_other_is_refused()
    {
        await InFastForward("NZD");
        var one = Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m)) with { ValueDate = Day(1) };
        var other = one with { ValueDate = Day(2) };
        await OnDay(3);
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => Post(one, meeting), () => Post(other, meeting));

        var posted = outcomes.OfType<PostingOutcome.Posted>().Single();
        Assert.That(outcomes, Is.EquivalentTo(new PostingOutcome[] { posted, Used(posted) }));
        Assert.That((await Row(one.Reference))!.ValueDate, Is.EqualTo(ReferenceEquals(outcomes[0], posted) ? Day(1) : Day(2)));
    }
}
