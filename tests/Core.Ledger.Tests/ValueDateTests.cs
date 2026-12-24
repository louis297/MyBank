using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL4 R2 and R3: the value date of a posting, and what is refused for it.</summary>
public sealed class ValueDateTests : PostingFixture
{
    private static readonly IReadOnlyDictionary<GlAccountNumber, GlAccountContent> NoChart = new Dictionary<GlAccountNumber, GlAccountContent>();

    [Test]
    public void A_posting_has_the_value_date_that_was_asked_and_the_booking_date_when_none_was()
    {
        Assert.That(Bookkeeping.ValueDate(Day(2), bookingDate: Day(4)), Is.EqualTo(Day(2)));
        Assert.That(Bookkeeping.ValueDate(null, bookingDate: Day(4)), Is.EqualTo(Day(4)));
    }

    [Test]
    public void A_value_date_from_the_first_business_date_to_the_business_date_is_taken_and_no_other()
    {
        foreach (var taken in new BusinessDate?[] { Day(1), Day(2), Day(4), null })
        {
            Assert.That(Bookkeeping.ReasonAgainst(taken, Day(4), Day(1)), Is.Null, $"{taken}");
        }

        Assert.That(Bookkeeping.ReasonAgainst(Day(5), Day(4), Day(1)), Is.EqualTo(new RefusalReason.ValueDateAfterBusinessDate(Day(4))));
        Assert.That(Bookkeeping.ReasonAgainst(Day(0), Day(4), Day(1)), Is.EqualTo(new RefusalReason.ValueDateBeforeFirstBusinessDate(Day(1))));
    }

    [Test]
    public void A_value_date_is_looked_at_after_the_lines_alone_and_before_the_chart()
    {
        var unknown = LedgerFixtures.GlAccountNumber();

        Assert.That(ReasonToRefuse(Debit(unknown, 1m)), Is.EqualTo(new RefusalReason.TooFewLines()));
        Assert.That(ReasonToRefuse(Debit(unknown, 1m), Credit(unknown, 2m)), Is.EqualTo(new RefusalReason.Unbalanced([Nzd])));
        Assert.That(ReasonToRefuse(Debit(unknown, 1m), Credit(unknown, 1m)), Is.EqualTo(new RefusalReason.ValueDateAfterBusinessDate(Day(4))));

        static RefusalReason? ReasonToRefuse(params PostingLine[] lines) => Bookkeeping.ReasonToRefuse(lines, Day(5), Day(4), Day(1), NoChart);
    }

    [Test]
    public void The_two_reasons_are_written_as_their_words()
    {
        Assert.That(new RefusalReason.ValueDateAfterBusinessDate(Day(4)).Word, Is.EqualTo("valueDateAfterBusinessDate"));
        Assert.That(new RefusalReason.ValueDateBeforeFirstBusinessDate(Day(1)).Word, Is.EqualTo("valueDateBeforeFirstBusinessDate"));
    }

    [Test]
    public async Task The_business_date_as_the_value_date_makes_the_posting_that_none_makes()
    {
        await OnTheSharedDatabase();
        var (cash, capital) = (await Cash(), await Capital());
        var none = Asked(Debit(cash, 100m), Credit(capital, 100m));
        var dated = Asked(Debit(cash, 100m), Credit(capital, 100m)) with { ValueDate = Today };

        await Posted(none);
        var posted = await Posted(dated);

        Assert.That((posted.BookingDate, posted.ValueDate), Is.EqualTo((Today, Today)));
        var (one, other) = ((await Row(none.Reference))!, (await Row(dated.Reference))!);
        Assert.That(
            (other.PostingKind, other.BookingDate, other.ValueDate, other.RecordedAt, other.AskedBy, other.Narrative, other.ReversesPostingId),
            Is.EqualTo((one.PostingKind, one.BookingDate, one.ValueDate, one.RecordedAt, one.AskedBy, one.Narrative, one.ReversesPostingId)));
    }

    [Test]
    public async Task A_value_date_outside_the_books_is_refused_and_uses_no_reference_up()
    {
        await OnTheSharedDatabase();
        var asked = Asked(Debit(await Cash(), 100m), Credit(await Capital(), 100m));

        await IsRefused(asked with { ValueDate = Today.AddDays(1) }, new RefusalReason.ValueDateAfterBusinessDate(Today));
        await IsRefused(asked with { ValueDate = Today.AddDays(-1) }, new RefusalReason.ValueDateBeforeFirstBusinessDate(Today));

        await Posted(asked with { ValueDate = Today });
    }

    [Test]
    public async Task A_posting_may_count_from_any_day_back_to_the_first_business_date()
    {
        await InFastForward("NZD");
        var (cash, capital) = (await Cash(), await Capital());
        await OnDay(4);

        foreach (var valueDate in new[] { Day(2), Day(1), Day(4) })
        {
            var asked = Dated(valueDate);
            var posted = await Posted(asked);
            var row = (await Row(asked.Reference))!;
            Assert.That((posted.BookingDate, posted.ValueDate), Is.EqualTo((Day(4), valueDate)));
            Assert.That((row.BookingDate, row.ValueDate), Is.EqualTo((Day(4), valueDate)));
        }

        await IsRefused(Dated(Day(0)), new RefusalReason.ValueDateBeforeFirstBusinessDate(Day(1)));
        await IsRefused(Dated(Day(5)), new RefusalReason.ValueDateAfterBusinessDate(Day(4)));

        PostingAsked Dated(BusinessDate valueDate) => Asked(Debit(cash, 1m), Credit(capital, 1m)) with { ValueDate = valueDate };
    }

    [Test]
    public async Task The_booking_date_is_the_business_date_whatever_value_date_comes_with_the_request()
    {
        await InFastForward("NZD");
        var (cash, capital) = (await Cash(), await Capital());
        await OnDay(2);

        var posted = await Posted(Asked(Debit(cash, 1m), Credit(capital, 1m)) with { ValueDate = Day(1) });

        Assert.That((posted.BookingDate, posted.ValueDate), Is.EqualTo((Day(2), Day(1))));
    }

    [Test]
    public async Task While_the_date_is_closing_no_value_date_is_looked_at()
    {
        await InFastForward("NZD");
        var asked = Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m)) with { ValueDate = Day(2) };
        await Closing().Start(First, CancellationToken.None);

        Assert.That(await Post(asked), Is.EqualTo(new PostingOutcome.NotTakingBusiness(NotTakingBusinessReason.Closing)));
    }

    [Test]
    public async Task Taking_the_business_date_gives_the_first_business_date_with_it()
    {
        await InFastForward();
        await OnDay(3);

        Assert.That(Done(await Take()), Is.EqualTo(new TakeBusinessDateOutcome.Taken(Day(3), Day(1))));
    }

    private async Task IsRefused(PostingAsked asked, RefusalReason reason)
    {
        Assert.That(await Post(asked), Is.EqualTo(new PostingOutcome.Refused(reason)));

        Assert.That(await Row(asked.Reference), Is.Null, $"{reason}");
    }
}
