using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>MG3 R6, R7 and R9: the balance of a GL account that was kept elsewhere before comes into the books, as at the close of the day before.</summary>
public sealed class GlOpeningPostingTests : PostingFixture
{
    private static readonly BusinessDate TheDate = BusinessDate.Of(2026, 12, 6);
    private static readonly BusinessDate TheDayBefore = BusinessDate.Of(2026, 12, 5);
    private static readonly BatchNumber Batch = BatchNumber.Of(1);
    private static readonly GlAccountNumber Transit = GlAccountNumber.Of("1090-NZD");
    private static readonly GlAccountNumber Settlement = GlAccountNumber.Of("1010-NZD");

    private ListLogger<GlOpeningPostings> Log { get; } = new();

    [TestCase(GlAccountType.Asset, Side.Debit)]
    [TestCase(GlAccountType.Expense, Side.Debit)]
    [TestCase(GlAccountType.Liability, Side.Credit)]
    [TestCase(GlAccountType.Equity, Side.Credit)]
    [TestCase(GlAccountType.Income, Side.Credit)]
    public async Task A_balance_above_zero_is_booked_on_the_side_that_raises_the_GL_account(GlAccountType type, Side side)
    {
        await Start(type);

        var outcome = await Bring(500m);

        Assert.That(outcome, Is.InstanceOf<GlOpeningPostingOutcome.Posted>());
        var posted = (GlOpeningPostingOutcome.Posted)outcome;
        Assert.That(posted.BookingDate, Is.EqualTo(TheDate));
        var posting = (await Postings.Read(posted.PostingId, CancellationToken.None))!;
        Assert.That(
            (posting.Reference.Value, posting.Kind, posting.BookingDate, posting.ValueDate, posting.AskedBy, posting.Narrative),
            Is.EqualTo(("OPN-000001-G-1010-NZD", PostingKind.Opening, TheDate, TheDate, "load", (Narrative?)null)));
        Assert.That(posting.Lines, Is.EqualTo(side == Side.Debit ? [Debit(Settlement, 500m), Credit(Transit, 500m)] : new[] { Debit(Transit, 500m), Credit(Settlement, 500m) }));
        Assert.That(await Stands(Settlement), Is.InstanceOf<GlAccountBalanceAnswer.Found>().With.Property("Balance").EqualTo(Money.Of(500m, Nzd)));
        Assert.That(Logged(), Is.EqualTo(new[]
        {
            (LogLevel.Information,
                $"Posted {posted.PostingId}, OPN-000001-G-1010-NZD: an opening of 2 lines, booked on 2026-12-06 with the value date 2026-12-06, which load asked for."),
        }));
    }

    [Test]
    public async Task A_balance_below_zero_is_booked_with_the_sides_exchanged()
    {
        await Start(GlAccountType.Liability);

        var outcome = await Bring(-20m);

        Assert.That(outcome, Is.InstanceOf<GlOpeningPostingOutcome.Posted>());
        var posting = (await Postings.Read(((GlOpeningPostingOutcome.Posted)outcome).PostingId, CancellationToken.None))!;
        Assert.That(posting.Lines, Is.EqualTo(new[] { Debit(Settlement, 20m), Credit(Transit, 20m) }));
    }

    [Test]
    public async Task The_same_request_again_is_told_what_was_posted_also_on_a_later_date_and_another_amount_is_refused()
    {
        await Start();
        var outcome = await Bring(500m);
        Assert.That(outcome, Is.InstanceOf<GlOpeningPostingOutcome.Posted>());
        var id = ((GlOpeningPostingOutcome.Posted)outcome).PostingId;

        foreach (var later in new[] { false, true })
        {
            if (later)
            {
                await Close(TheDate);
            }

            Assert.That(await Bring(500m), Is.EqualTo(new GlOpeningPostingOutcome.AlreadyPosted(id, TheDate)));
            Assert.That(await Bring(500.01m), Is.EqualTo(new GlOpeningPostingOutcome.RefusedByTheLedger(new RefusalReason.ReferenceUsed(id))));
        }

        Assert.That(await LinesAgainst(Settlement), Is.EqualTo(1));
        Assert.That(Logged()[1..], Is.EqualTo(new[] { (LogLevel.Warning, "Refused OPN-000001-G-1010-NZD: referenceUsed."), (LogLevel.Warning, "Refused OPN-000001-G-1010-NZD: referenceUsed.") }));
    }

    [Test]
    public async Task What_does_not_hold_as_at_the_day_before_the_business_date_is_refused()
    {
        await Start();

        foreach (var asAt in new[] { BusinessDate.Of(2026, 12, 4), TheDate })
        {
            Assert.That(await Bring(500m, asAt: asAt), Is.EqualTo(new GlOpeningPostingOutcome.Refused(new GlOpeningRefusal.NotTheDayBefore(TheDate))));
        }

        await Close(TheDate);
        Assert.That(await Bring(500m), Is.EqualTo(new GlOpeningPostingOutcome.Refused(new GlOpeningRefusal.NotTheDayBefore(TheDate.AddDays(1)))));

        Assert.That(await LinesAgainst(Settlement), Is.Zero);
        Assert.That(Logged(), Has.Length.EqualTo(3).And.All.EqualTo((LogLevel.Information, "Refused OPN-000001-G-1010-NZD: notTheDayBefore.")));
    }

    [Test]
    public async Task While_the_core_takes_no_business_it_is_to_be_tried_again_later()
    {
        await Start();
        await Closing().Start(TheDate, CancellationToken.None);

        Assert.That(await Bring(500m), Is.EqualTo(new GlOpeningPostingOutcome.TryAgainLater()));
        Assert.That(await LinesAgainst(Settlement), Is.Zero);
        Assert.That(Log.Entries, Is.Empty);
    }

    [Test]
    public async Task In_a_core_with_no_business_date_it_is_to_be_tried_again_later()
    {
        await Empty();

        Assert.That(await Bring(500m), Is.EqualTo(new GlOpeningPostingOutcome.TryAgainLater()));
    }

    [Test]
    public async Task What_the_chart_does_not_allow_is_refused_with_the_first_reason()
    {
        await Start();
        await Open("2010-NZD", GlAccountType.Liability, hasSubledger: true);
        await Open("1090-USD", GlAccountType.Asset, Usd);
        var (unknown, deposits, inUsd) = (GlAccountNumber.Of("9999-NZD"), GlAccountNumber.Of("2010-NZD"), GlAccountNumber.Of("1090-USD"));

        Assert.That(await Refusal(unknown, Transit), Is.EqualTo(new GlOpeningRefusal.UnknownGlAccount(unknown)));
        Assert.That(await Refusal(Settlement, unknown), Is.EqualTo(new GlOpeningRefusal.UnknownGlAccount(unknown)));
        Assert.That(await Refusal(unknown, unknown), Is.EqualTo(new GlOpeningRefusal.UnknownGlAccount(unknown)));
        Assert.That(await Refusal(Settlement, Settlement), Is.EqualTo(new GlOpeningRefusal.SameGlAccount()));
        Assert.That(await Refusal(deposits, deposits), Is.EqualTo(new GlOpeningRefusal.SameGlAccount()));
        Assert.That(await Refusal(deposits, Transit), Is.EqualTo(new GlOpeningRefusal.HasSubledger(deposits)));
        Assert.That(await Refusal(Settlement, deposits), Is.EqualTo(new GlOpeningRefusal.HasSubledger(deposits)));
        Assert.That(await Refusal(Settlement, inUsd), Is.EqualTo(new GlOpeningRefusal.WrongCurrency(inUsd, Usd)));
        Assert.That(await Refusal(inUsd, Transit), Is.EqualTo(new GlOpeningRefusal.WrongCurrency(inUsd, Usd)));

        async Task<GlOpeningRefusal?> Refusal(GlAccountNumber glAccount, GlAccountNumber transit) =>
            (await Bring(500m, glAccount, transit) as GlOpeningPostingOutcome.Refused)?.Reason;
    }

    [Test]
    public void A_balance_of_zero_is_a_mistake_of_the_caller() =>
        Assert.That(
            () => new GlOpeningPostings(new Platform.ModuleTransactions("none"), Taking, Engine(), Log).Post(
                Batch, TheDayBefore, Settlement, Money.Zero(Nzd), Transit, AskedBy.Of("load"), CancellationToken.None),
            Throws.ArgumentException);

    [Test]
    public async Task Two_requests_at_once_for_one_GL_account_make_one_posting()
    {
        await Start();
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => Bring(500m, time: meeting), () => Bring(500m, time: meeting));

        var posted = outcomes.OfType<GlOpeningPostingOutcome.Posted>().Single();
        Assert.That(outcomes, Is.EquivalentTo(new GlOpeningPostingOutcome[] { posted, new GlOpeningPostingOutcome.AlreadyPosted(posted.PostingId, TheDate) }));
        Assert.That(await LinesAgainst(Settlement), Is.EqualTo(1));
    }

    [Test]
    public async Task What_the_two_sides_of_a_batch_bring_leaves_the_migration_transit_account_at_zero()
    {
        await Start();
        await Open("2030-NZD", GlAccountType.Liability);
        Assert.That(await Bring(500m), Is.InstanceOf<GlOpeningPostingOutcome.Posted>());

        Assert.That(await Bring(500m, GlAccountNumber.Of("2030-NZD")), Is.InstanceOf<GlOpeningPostingOutcome.Posted>());

        Assert.That(await Stands(Transit), Is.InstanceOf<GlAccountBalanceAnswer.Found>().With.Property("Balance").EqualTo(Money.Zero(Nzd)));
        var trial = await new TrialBalanceReading(Transactions()).AsTheBooksStand(CancellationToken.None);
        Assert.That(trial.IsBalanced, Is.True);
    }

    /// <summary>A core on the business date 2026-12-06, with the migration transit account and a GL account of this type.</summary>
    private async Task Start(GlAccountType type = GlAccountType.Asset)
    {
        await InFastForwardFrom(TheDate, "NZD", "USD");
        await Open(Transit.Value, GlAccountType.Asset);
        await Open(Settlement.Value, type);
    }

    private async Task Open(string number, GlAccountType type, Currency? currency = null, bool hasSubledger = false) => Assert.That(
        await Opening().Open(
            GlAccountNumber.Of(number), new GlAccountContent(GlAccountName.Of(number), type, currency ?? Nzd, hasSubledger), AskedBy.Of("local"), CancellationToken.None),
        Is.InstanceOf<OpenGlAccountOutcome.Opened>());

    private Task<GlOpeningPostingOutcome> Bring(decimal balance, GlAccountNumber? glAccount = null, GlAccountNumber? transit = null, BusinessDate? asAt = null, TimeProvider? time = null) =>
        new GlOpeningPostings(Transactions(), Taking, Engine(time), Log).Post(
            Batch, asAt ?? TheDayBefore, glAccount ?? Settlement, Money.Of(balance, Nzd), transit ?? Transit, AskedBy.Of("load"), CancellationToken.None);

    private (LogLevel Level, string Message)[] Logged() => [.. Log.Entries.Select(entry => (entry.Level, entry.Message))];
}
