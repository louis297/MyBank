using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>PE3 R6: a posting for the close of a business date, which EOD makes while the date is closing.</summary>
public sealed class ClosePostingTests : PostingFixture
{
    [Test]
    public async Task While_the_date_is_closing_a_posting_for_its_close_is_booked_on_it()
    {
        await InFastForward("NZD");
        var asked = await OfEod();
        await Start(First);

        var posted = await PostedForTheClose(asked, First);

        Assert.That((posted.BookingDate, posted.ValueDate), Is.EqualTo((First, First)));
        var row = (await Row(asked.Reference))!;
        Assert.That((row.BookingDate, row.ValueDate, row.AskedBy, row.RecordedAt), Is.EqualTo((First, First, "eod", Clock.GetUtcNow())));
        Assert.That(await LineRows(posted.PostingId), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task The_same_posting_with_no_date_of_a_close_is_not_made()
    {
        await InFastForward("NZD");
        var asked = await OfEod();
        await Start(First);

        Assert.That(await Post(asked), Is.EqualTo(new PostingOutcome.NotTakingBusiness(NotTakingBusinessReason.Closing)));
        Assert.That(await Row(asked.Reference), Is.Null);

        await PostedForTheClose(asked, First);
    }

    [Test]
    public async Task For_the_close_of_a_date_that_is_not_closing_nothing_is_posted()
    {
        await InFastForward("NZD");
        var asked = await OfEod();
        Assert.That(await PostForTheClose(asked, First), Is.EqualTo(new PostingOutcome.NotClosing(NotClosingReason.Open)));

        await Start(First);
        Assert.That(await PostForTheClose(asked, Day(2)), Is.EqualTo(new PostingOutcome.NotClosing(NotClosingReason.NotReached)));

        await Finish(First);
        Assert.That(await PostForTheClose(asked, First), Is.EqualTo(new PostingOutcome.NotClosing(NotClosingReason.Closed)));

        Assert.That(await Row(asked.Reference), Is.Null);
    }

    [Test]
    public async Task A_repeat_is_told_the_posting_that_exists_also_when_the_date_has_closed()
    {
        await InFastForward("NZD");
        var asked = await OfEod();
        await Start(First);
        var first = Again(await PostedForTheClose(asked, First));

        Assert.That(await PostForTheClose(asked, First), Is.EqualTo(first));

        await Finish(First);
        Assert.That(await PostForTheClose(asked, First), Is.EqualTo(first));
        Assert.That(await LinesAgainst(asked.Lines[0].GlAccount), Is.EqualTo(1));
    }

    [Test]
    public async Task Its_value_date_may_be_before_the_closing_date_and_not_after_it()
    {
        await InFastForward("NZD");
        await OnDay(2);
        var asked = await OfEod();
        await Start(Day(2));

        Assert.That(
            await PostForTheClose(asked with { ValueDate = Day(3) }, Day(2)), Is.EqualTo(new PostingOutcome.Refused(new RefusalReason.ValueDateAfterBusinessDate(Day(2)))));

        var posted = await PostedForTheClose(asked with { ValueDate = Day(1) }, Day(2));
        Assert.That((posted.BookingDate, posted.ValueDate), Is.EqualTo((Day(2), Day(1))));
    }

    [Test]
    public async Task One_that_does_not_balance_is_refused_as_any_other()
    {
        await InFastForward("NZD");
        var asked = Asked(Debit(await Cash(), 2m), Credit(await Capital(), 1m));
        await Start(First);

        Assert.That(await PostForTheClose(asked, First), Is.EqualTo(new PostingOutcome.Refused(new RefusalReason.Unbalanced([Nzd]))));
        Assert.That(await Row(asked.Reference), Is.Null);
    }

    /// <summary>A movement of two GL accounts of the test's own, which <c>eod</c> asks for.</summary>
    private async Task<PostingAsked> OfEod() => Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m)) with { AskedBy = AskedBy.Of("eod") };

    private async Task Start(BusinessDate date) => Assert.That(await Closing().Start(date, CancellationToken.None), Is.InstanceOf<StartCloseOutcome.Started>());

    private async Task Finish(BusinessDate date) => Assert.That(await Closing().Finish(date, CancellationToken.None), Is.InstanceOf<FinishCloseOutcome.Closed>());

    private async Task<PostingOutcome> PostForTheClose(PostingAsked asked, BusinessDate closing) =>
        Done(await Transactions().RecordOnce((transaction, token) => Engine().PostForTheClose(transaction, asked, closing, token), CancellationToken.None));

    private async Task<PostingOutcome.Posted> PostedForTheClose(PostingAsked asked, BusinessDate closing)
    {
        var outcome = await PostForTheClose(asked, closing);
        Assert.That(outcome, Is.InstanceOf<PostingOutcome.Posted>());
        return (PostingOutcome.Posted)outcome;
    }
}
