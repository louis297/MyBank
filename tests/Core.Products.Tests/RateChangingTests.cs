using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Openings;
using MyBank.Core.Products.Rates;
using MyBank.Core.Products.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R12, R19 and R20: changing the rates of a product.</summary>
public sealed class RateChangingTests : ProductsFixture
{
    private static readonly ChangeRatesOutcome TryAgainLater = new ChangeRatesOutcome.TryAgainLater();

    [TestCase("a", true)]
    [TestCase("SNZD-2026-11-03", true)]
    [TestCase("abcdefghijklmnopqrstuvwxyz012345678", true)]
    [TestCase("abcdefghijklmnopqrstuvwxyz0123456789", false)]
    [TestCase("", false)]
    [TestCase("a b", false)]
    [TestCase("a_b", false)]
    [TestCase(null, false)]
    public void A_request_id_is_1_to_35_letters_digits_and_hyphens(string? text, bool isOne)
    {
        Assert.That(RequestId.TryOf(text, out var id), Is.EqualTo(isOne));
        Assert.That(id?.Value, Is.EqualTo(isOne ? text : null));
    }

    [Test]
    public async Task The_rates_are_changed_by_a_rate_set_with_the_next_number()
    {
        await OnTheSharedDatabase();
        var (code, request) = (await Product(Savings(await Deposits())), NewRequest());
        Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.That(await ChangeRates(request, code, Today.AddDays(1), Rates(4.38m)), Is.EqualTo(Changed(2)));

        var rows = await RateSetRows(code);
        Assert.That(rows, Has.Count.EqualTo(2));
        Assert.That(
            (rows[1].RateSetNumber, rows[1].Currency, rows[1].HoldsFrom, rows[1].SetOn, rows[1].SetBy, rows[1].SetAt, rows[1].RequestId),
            Is.EqualTo((2, Nzd, Today.AddDays(1), Today, "local", Afternoon.AddMinutes(1), request.Value)));
        Assert.That(await TierRows(code, 2), Is.EqualTo(new[] { (1, Money.Zero(Nzd), 4.38m) }));
        Assert.That(await TierRows(code, 1), Is.EqualTo(new[] { (1, Money.Zero(Nzd), 3.65m) }), "the first is as it was");
        Assert.That(ChangeLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Changed the rates of the product {code}: the rate set 2 holds from 2030-01-02, for the request {request}, which local sent."),
        }));
    }

    [Test]
    public async Task The_rates_are_changed_to_tiers_and_back_to_one()
    {
        await InFastForward();
        var code = await Product(Savings(await Deposits()));

        await Changed(2, code, Day(3), ThreeTiers);
        await Changed(3, code, Day(5), OneTier);

        Assert.That(await TierRows(code, 2), Is.EqualTo(new[] { (1, Money.Zero(Nzd), 1.825m), (2, Money.Of(10000m, Nzd), 3.65m), (3, Money.Of(50000m, Nzd), 5.475m) }));
        Assert.That(await TierRows(code, 3), Is.EqualTo(new[] { (1, Money.Zero(Nzd), 3.65m) }));
    }

    [Test]
    public async Task The_same_request_again_is_told_the_number_that_the_first_was_given()
    {
        await OnTheSharedDatabase();
        var (code, request) = (await Product(Savings(await Deposits())), NewRequest());
        await ChangeRates(request, code, Today.AddDays(1), ThreeTiers);

        Assert.That(await ChangeRates(request, code, Today.AddDays(1), ThreeTiers), Is.EqualTo(AlreadyChanged(2)));
        Assert.That(await ChangeRates(request, code, Today.AddDays(1), ThreeTiers, "another"), Is.EqualTo(AlreadyChanged(2)), "who asks is not content");

        Assert.That((await RateSetRows(code)).Count(row => row.RequestId == request.Value), Is.EqualTo(1));
        Assert.That(ChangeLog.Entries, Has.Count.EqualTo(1), "a repeat logs nothing");
    }

    [Test]
    public async Task The_request_that_opened_the_product_finds_it_open_after_a_change()
    {
        await OnTheSharedDatabase();
        var (code, content) = (NewCode(), Savings(await Deposits()));
        await OpenProduct(code, content);
        await Changed(2, code, Today.AddDays(1), Rates(4.38m));

        Assert.That(await OpenProduct(code, content), Is.EqualTo(new OpenProductOutcome.AlreadyOpen()));
    }

    [Test]
    public async Task A_request_id_with_other_content_is_reused_and_nothing_is_written()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();
        var (code, other, request) = (await Product(Savings(deposits)), await Product(Savings(deposits)), NewRequest());
        await ChangeRates(request, code, Today.AddDays(1), Rates(4.38m));

        foreach (var (product, date, tiers, what) in new[]
        {
            (code, Today.AddDays(2), Rates(4.38m), "another date"),
            (code, Today.AddDays(1), Rates(4.39m), "another rate"),
            (code, Today.AddDays(1), Tiers.Of(Tier(0m, 4.38m), Tier(100m, 5m)), "a second tier"),
            (other, Today.AddDays(1), Rates(4.38m), "another product"),
        })
        {
            var before = ChangeLog.Entries.Count;

            Assert.That(await ChangeRates(request, product, date, tiers, "another"), Is.EqualTo(new ChangeRatesOutcome.RequestIdReused()), what);

            Assert.That(ChangeLog.Entries.Skip(before).Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
            {
                (LogLevel.Warning, $"another sent the request id {request} again, to change the rates of a product. It made a change with other content."),
            }));
        }

        Assert.That(((await RateSetRows(code)).Count, (await RateSetRows(other)).Count), Is.EqualTo((2, 1)));
    }

    [Test]
    public async Task A_change_that_the_bank_cannot_make_is_refused_with_its_reason()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();
        var (savings, plain, unknown) = (await Product(Savings(deposits)), await Product(Plain(deposits)), NewCode());
        var request = NewRequest();

        foreach (var (code, date, tiers, reason, word) in new (ProductCode, BusinessDate, Tiers, ProductRefusal, string)[]
        {
            (unknown, Today.AddDays(1), OneTier, new ProductRefusal.UnknownProduct(), "unknownProduct"),
            (plain, Today.AddDays(1), OneTier, new ProductRefusal.PaysNoInterest(), "paysNoInterest"),
            (savings, Today.AddDays(1), Rates(3.65m, Usd), new ProductRefusal.WrongCurrency(Nzd), "wrongCurrency"),
            (savings, Today, OneTier, new ProductRefusal.NotAfterBusinessDate(Today), "notAfterBusinessDate"),
            (savings, Today.AddDays(-1), OneTier, new ProductRefusal.NotAfterBusinessDate(Today), "notAfterBusinessDate"),
            (savings, Today, Rates(3.65m, Usd), new ProductRefusal.WrongCurrency(Nzd), "wrongCurrency"),
        })
        {
            var before = ChangeLog.Entries.Count;

            Assert.That(await ChangeRates(request, code, date, tiers), Is.EqualTo(new ChangeRatesOutcome.Refused(reason)));

            Assert.That(ChangeLog.Entries.Skip(before).Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
            {
                (LogLevel.Information, $"Refused to change the rates of the product {code}: {word}."),
            }));
        }

        Assert.That(((await RateSetRows(savings)).Count, (await RateSetRows(plain)).Count), Is.EqualTo((1, 0)));
        Assert.That(await ChangeRates(request, savings, Today.AddDays(1), OneTier), Is.EqualTo(Changed(2)), "a refusal uses up no request id and no number");
    }

    [Test]
    public async Task The_numbers_of_each_product_run_on_with_no_gap()
    {
        await InFastForward();
        var deposits = await Deposits();
        var (one, other) = (await Product(Savings(deposits)), await Product(Savings(deposits)));

        await Changed(2, one, Day(3), Rates(1m));
        Assert.That(await ChangeRates(NewRequest(), one, Day(1), Rates(2m)), Is.InstanceOf<ChangeRatesOutcome.Refused>());
        await Changed(3, one, Day(4), Rates(2m));
        await Changed(2, other, Day(3), Rates(1m));
        await Changed(4, one, Day(5), Rates(3m));

        Assert.That((await RateSetRows(one)).Select(row => row.RateSetNumber), Is.EqualTo(new[] { 1, 2, 3, 4 }));
        Assert.That((await RateSetRows(other)).Select(row => row.RateSetNumber), Is.EqualTo(new[] { 1, 2 }));
    }

    [Test]
    public async Task A_change_from_before_another_holds_until_that_one_begins()
    {
        await InFastForward();
        var code = await Product(Savings(await Deposits()));
        await Changed(2, code, BusinessDate.Of(2027, 4, 1), Rates(4m));
        await Changed(3, code, BusinessDate.Of(2027, 3, 20), Rates(5m));

        Assert.That(
            (await HoldingOn(code, 2027, 3, 19), await HoldingOn(code, 2027, 3, 20), await HoldingOn(code, 2027, 3, 31), await HoldingOn(code, 2027, 4, 1)),
            Is.EqualTo((1, 3, 3, 2)));
        Assert.That((await Read(code)).RateSets.Select(rateSet => rateSet.Span), Is.EqualTo(new RateSetSpan[]
        {
            new RateSetSpan.HoldsTo(BusinessDate.Of(2027, 3, 19)), new RateSetSpan.NothingEndsIt(), new RateSetSpan.HoldsTo(BusinessDate.Of(2027, 3, 31)),
        }));
    }

    [Test]
    public async Task A_change_from_the_date_of_another_replaces_it_and_a_late_repeat_of_that_one_changes_nothing()
    {
        await InFastForward();
        var code = await Product(Savings(await Deposits()));
        var april = BusinessDate.Of(2027, 4, 1);
        var wrong = await Changed(2, code, april, Rates(36.5m));
        await Changed(3, code, april, Rates(3.65m));

        Assert.That(await HoldingOn(code, 2027, 4, 1), Is.EqualTo(3));
        Assert.That((await Read(code)).RateSets[1].Span, Is.EqualTo(new RateSetSpan.ReplacedBy(RateSetNumber.Of(3))));

        Assert.That(await ChangeRates(wrong, code, april, Rates(36.5m)), Is.EqualTo(AlreadyChanged(2)));

        Assert.That(await RateSetRows(code), Has.Count.EqualTo(3));
        Assert.That(await HoldingOn(code, 2027, 4, 1), Is.EqualTo(3));
    }

    [Test]
    public async Task A_change_is_taken_back_by_one_with_the_tiers_from_before_it()
    {
        await InFastForward();
        var code = await Product(Savings(await Deposits()));
        var april = BusinessDate.Of(2027, 4, 1);
        await Changed(2, code, april, Rates(4.38m));
        await Changed(3, code, april, OneTier);

        var read = await Read(code);
        Assert.That(read.RateSets.Single(rateSet => rateSet.Number == RateSetCalendar.HoldingOn(Starts(read.RateSets), april)).Tiers, Is.EqualTo(OneTier));
    }

    [Test]
    public async Task The_rates_of_a_date_that_has_come_are_never_changed()
    {
        await InFastForward();
        var code = await Product(Savings(await Deposits()));
        await Changed(2, code, Day(3), Rates(4.38m));
        await OnDay(3);

        foreach (var day in new[] { 3, 2 })
        {
            Assert.That(
                await ChangeRates(NewRequest(), code, Day(day), Rates(5m)), Is.EqualTo(new ChangeRatesOutcome.Refused(new ProductRefusal.NotAfterBusinessDate(Day(3)))), $"day {day}");
        }

        await Changed(3, code, Day(4), Rates(5m));

        Assert.That((await HoldingOn(code, 2027, 3, 1), await HoldingOn(code, 2027, 3, 2), await HoldingOn(code, 2027, 3, 3)), Is.EqualTo((1, 1, 2)));
        Assert.That((await RateSetRows(code))[2].SetOn, Is.EqualTo(Day(3)));
    }

    [Test]
    public async Task Of_two_at_once_with_one_request_id_one_changes_the_rates_and_the_other_is_told_its_number()
    {
        await InFastForward();
        var (code, request) = (await Product(Savings(await Deposits())), NewRequest());

        var outcomes = await AtOnce(
            code, () => ChangeRates(request, code, Day(3), Rates(4.38m), lockTimeout: Patient), () => ChangeRates(request, code, Day(3), Rates(4.38m), "another", Patient));

        Assert.That(outcomes, Is.EquivalentTo(new[] { Changed(2), AlreadyChanged(2) }));
        Assert.That(await RateSetRows(code), Has.Count.EqualTo(2));
        Assert.That(ChangeLog.Entries, Has.Count.EqualTo(1), "the one that was run once more logged nothing");
    }

    [Test]
    public async Task Two_at_once_with_two_request_ids_are_made_one_after_the_other()
    {
        await InFastForward();
        var code = await Product(Savings(await Deposits()));

        var outcomes = await AtOnce(
            code, () => ChangeRates(NewRequest(), code, Day(3), Rates(4m), lockTimeout: Patient), () => ChangeRates(NewRequest(), code, Day(3), Rates(5m), lockTimeout: Patient));

        Assert.That(outcomes, Is.EquivalentTo(new[] { Changed(2), Changed(3) }));
        Assert.That(await RateSetRows(code), Has.Count.EqualTo(3));
    }

    [Test]
    public async Task A_change_waits_for_the_row_of_its_product_and_one_of_another_product_does_not()
    {
        await InFastForward();
        var deposits = await Deposits();
        var (code, other) = (await Product(Savings(deposits)), await Product(Savings(deposits)));
        Task<ChangeRatesOutcome> waits;
        await using (var held = await HeldProduct.Take(Database, code))
        {
            waits = ChangeRates(NewRequest(), code, Day(3), Rates(4m), lockTimeout: Patient);
            await held.UntilWaiting(1);

            Assert.That(await ChangeRates(NewRequest(), other, Day(3), Rates(4m), lockTimeout: Brief), Is.EqualTo(Changed(2)));
            Assert.That((waits.IsCompleted, await held.Waiting()), Is.EqualTo((false, 1)));
        }

        Assert.That(await waits, Is.EqualTo(Changed(2)));
    }

    [Test]
    public async Task A_change_that_lost_a_lock_once_is_run_once_more_and_changes_and_logs_once()
    {
        await InFastForward();
        var code = await Product(Savings(await Deposits()));
        await using var held = await HeldForOneRun.Take(Database, "core.RateTier", Clock);

        Assert.That(await ChangeRates(NewRequest(), code, Day(3), Rates(4.38m), lockTimeout: Brief, time: held), Is.EqualTo(Changed(2)));

        Assert.That(held.Reads, Is.EqualTo(2), "the first run lost the lock, and the second did not");
        Assert.That((await RateSetRows(code)).Select(row => row.RateSetNumber), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(ChangeLog.Entries, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task While_the_core_is_not_taking_business_no_rates_are_changed_and_a_repeat_is_answered()
    {
        await InFastForward();
        var code = await Product(Savings(await Deposits()));
        var before = await Changed(2, code, Day(3), Rates(4.38m));
        await StartAlone();

        Assert.That(await ChangeRates(NewRequest(), code, Day(4), Rates(5m)), Is.EqualTo(TryAgainLater));
        Assert.That(await ChangeRates(before, code, Day(3), Rates(4.38m)), Is.EqualTo(AlreadyChanged(2)));
        Assert.That(await ChangeRates(before, code, Day(3), Rates(5m)), Is.EqualTo(new ChangeRatesOutcome.RequestIdReused()));

        Assert.That(await RateSetRows(code), Has.Count.EqualTo(2));
    }

    /// <summary>Begins two changes of a product, and lets them go on once both have looked for a repeat and wait for the row of the product.</summary>
    private async Task<ChangeRatesOutcome[]> AtOnce(ProductCode code, Func<Task<ChangeRatesOutcome>> one, Func<Task<ChangeRatesOutcome>> other)
    {
        Task<ChangeRatesOutcome>[] both;
        await using (var held = await HeldProduct.Take(Database, code))
        {
            both = [one(), other()];
            await held.UntilWaiting(2);
        }

        return await Task.WhenAll(both);
    }

    private async Task<int?> HoldingOn(ProductCode code, int year, int month, int day) =>
        RateSetCalendar.HoldingOn(Starts((await Read(code)).RateSets), BusinessDate.Of(year, month, day))?.Value;

    private static IEnumerable<RateSetStart> Starts(IEnumerable<Reads.RateSet> rateSets) => rateSets.Select(rateSet => new RateSetStart(rateSet.Number, rateSet.HoldsFrom));

    private static ChangeRatesOutcome Changed(int number) => new ChangeRatesOutcome.Changed(RateSetNumber.Of(number));

    private static ChangeRatesOutcome AlreadyChanged(int number) => new ChangeRatesOutcome.AlreadyChanged(RateSetNumber.Of(number));
}
