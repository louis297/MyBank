using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R7, R10 and R23: the currencies that the new core keeps its books in.</summary>
public sealed class LedgerCurrencyTests : LedgerFixture
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");

    [Test]
    public async Task A_currency_is_kept_once_with_the_business_date_the_name_and_the_time()
    {
        await InFastForward();

        Assert.That(await Keep(Nzd), Is.EqualTo(new KeepCurrencyOutcome.Kept()));

        Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.That(await Keep(Nzd), Is.EqualTo(new KeepCurrencyOutcome.AlreadyKept()));
        Assert.That(await Keep(Nzd, "another"), Is.EqualTo(new KeepCurrencyOutcome.AlreadyKept()));
        Assert.That(await Kept(), Is.EqualTo(new[] { new LedgerCurrency(Nzd, First, "local", Afternoon) }));
        Assert.That(KeepingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, "Added the ledger currency NZD, which local asked for."),
        }));
    }

    [Test]
    public async Task The_chart_gives_them_in_the_order_of_their_codes()
    {
        await InFastForward();
        Assert.That(await Kept(), Is.Empty);

        foreach (var code in new[] { "NZD", "KWD", "JPY" })
        {
            Assert.That(await Keep(Currency.FromCode(code)), Is.EqualTo(new KeepCurrencyOutcome.Kept()));
        }

        Assert.That((await Kept()).Select(currency => currency.Currency.Code), Is.EqualTo(new[] { "JPY", "KWD", "NZD" }));
    }

    [Test]
    public async Task Of_two_at_once_one_keeps_it_and_the_other_is_told_that_it_is_kept()
    {
        await InFastForward();
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => Keep(Usd, "local", meeting), () => Keep(Usd, "another", meeting));

        Assert.That(outcomes, Is.EquivalentTo(new KeepCurrencyOutcome[] { new KeepCurrencyOutcome.Kept(), new KeepCurrencyOutcome.AlreadyKept() }));
        Assert.That(await Kept(), Has.Count.EqualTo(1));
        Assert.That(KeepingLog.Entries, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task While_the_core_is_not_taking_business_none_is_kept()
    {
        await InFastForward();
        await Closing().Start(First, CancellationToken.None);

        Assert.That(await Keep(Usd), Is.EqualTo(new KeepCurrencyOutcome.TryAgainLater()));

        Assert.That(await Kept(), Is.Empty);
        Assert.That(KeepingLog.Entries, Is.Empty);
    }

    [Test]
    public async Task A_core_with_no_first_business_date_keeps_none()
    {
        await Empty();

        Assert.That(await Keep(Usd), Is.EqualTo(new KeepCurrencyOutcome.TryAgainLater()));

        Assert.That(await Kept(), Is.Empty);
    }

    [Test]
    public async Task While_another_holds_the_business_date_it_is_to_be_tried_again_later()
    {
        await InFastForward();
        await using var held = await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive");

        Assert.That(await Keeping(lockTimeout: Short).Keep(Usd, AskedBy.Of("local"), CancellationToken.None), Is.EqualTo(new KeepCurrencyOutcome.TryAgainLater()));

        Assert.That(await Kept(), Is.Empty);
    }

    private Task<KeepCurrencyOutcome> Keep(Currency currency, string askedBy = "local", TimeProvider? time = null) =>
        Keeping(time).Keep(currency, AskedBy.Of(askedBy), CancellationToken.None);

    private async Task<IReadOnlyList<LedgerCurrency>> Kept() => (await Chart.Read(CancellationToken.None)).Currencies;
}
