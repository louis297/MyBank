using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R10: what makes the tiers of a rate set, and the parts of a balance that lie in them.</summary>
public sealed class TiersTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");
    private static readonly Currency Jpy = Currency.FromCode("JPY");
    private static readonly Currency Kwd = Currency.FromCode("KWD");

    /// <summary>The tiers of TNZD (R25).</summary>
    private static Tier[] Three => [Tier(0m, 1.825m), Tier(10000m, 3.65m), Tier(50000m, 5.475m)];

    private static IEnumerable<TestCaseData> Made()
    {
        yield return new TestCaseData((object)new[] { Tier(0m, 3.65m) }).SetName("Tiers: one from zero");
        yield return new TestCaseData((object)Three).SetName("Tiers: three");
        yield return new TestCaseData((object)Rising(10)).SetName("Tiers: ten");
        yield return new TestCaseData((object)new[] { Tier(0m, 3.65m), Tier(100m, 1m), Tier(200m, 0m) }).SetName("Tiers: with rates that fall");
        yield return new TestCaseData((object)new[] { Tier(0m, 1m, Jpy), Tier(1000000m, 2m, Jpy) }).SetName("Tiers: in JPY");
        yield return new TestCaseData((object)new[] { Tier(0.000m, 1m, Kwd), Tier(1000.500m, 2m, Kwd) }).SetName("Tiers: in KWD");
    }

    [TestCaseSource(nameof(Made))]
    public void Tiers_in_one_currency_that_begin_at_zero_and_rise_make_tiers(Tier[] given)
    {
        Assert.That(Tiers.TryOf(given, out var tiers), Is.True);
        Assert.That(tiers?.InOrder, Is.EqualTo(given));
        Assert.That(tiers?.Currency, Is.EqualTo(given[0].From.Currency));
        Assert.That(Tiers.Of(given), Is.EqualTo(tiers));
    }

    private static IEnumerable<TestCaseData> None()
    {
        yield return new TestCaseData((object)Array.Empty<Tier>()).SetName("No tiers: no tier");
        yield return new TestCaseData((object)Rising(11)).SetName("No tiers: eleven");
        yield return new TestCaseData((object)new[] { Tier(0.01m, 3.65m) }).SetName("No tiers: a first from 0.01");
        yield return new TestCaseData((object)new[] { Tier(0m, 1m), Tier(0m, 2m) }).SetName("No tiers: a second from the amount of the first");
        yield return new TestCaseData((object)new[] { Tier(0m, 1m), Tier(100m, 2m), Tier(99.99m, 3m) }).SetName("No tiers: a third from below the second");
        yield return new TestCaseData((object)new[] { Tier(0m, 1m), Tier(100m, 2m, Usd) }).SetName("No tiers: NZD and USD together");
    }

    [TestCaseSource(nameof(None))]
    public void Any_others_make_none(Tier[] given)
    {
        Assert.That(Tiers.TryOf(given, out var tiers), Is.False);
        Assert.That(tiers, Is.Null);
        Assert.That(() => Tiers.Of(given), Throws.ArgumentException);
    }

    [Test]
    public void A_tier_does_not_begin_below_zero()
    {
        Assert.That(Core.Products.Domain.Tier.TryOf(Money.Of(-0.01m, Nzd), AnnualRate.Of(1m), out var tier), Is.False);
        Assert.That(tier, Is.Null);
        Assert.That(() => Tier(-0.01m, 1m), Throws.ArgumentException);
    }

    [Test]
    public void Tiers_are_the_same_when_their_amounts_and_their_rates_are_place_for_place()
    {
        var tiers = Tiers.Of(Three);

        Assert.That(tiers, Is.EqualTo(Tiers.Of(Tier(0.00m, 1.8250m), Tier(10000.00m, 3.650m), Tier(50000.0m, 5.475m))));
        Assert.That(tiers.GetHashCode(), Is.EqualTo(Tiers.Of(Three).GetHashCode()));
        Assert.That(tiers, Is.Not.EqualTo(Tiers.Of(Tier(0m, 1.825m), Tier(10000m, 3.66m), Tier(50000m, 5.475m))), "one rate changed");
        Assert.That(tiers, Is.Not.EqualTo(Tiers.Of(Tier(0m, 1.825m), Tier(10000.01m, 3.65m), Tier(50000m, 5.475m))), "one amount changed");
        Assert.That(tiers, Is.Not.EqualTo(Tiers.Of(Tier(0m, 1.825m), Tier(10000m, 3.65m))), "the third left out");
    }

    /// <summary>The table "The parts of a balance, by hand" of PE1.</summary>
    [TestCase("-5.00", "0.00", "0.00", "0.00")]
    [TestCase("0.00", "0.00", "0.00", "0.00")]
    [TestCase("0.01", "0.01", "0.00", "0.00")]
    [TestCase("4000.00", "4000.00", "0.00", "0.00")]
    [TestCase("10000.00", "10000.00", "0.00", "0.00")]
    [TestCase("10000.01", "10000.00", "0.01", "0.00")]
    [TestCase("50000.00", "10000.00", "40000.00", "0.00")]
    [TestCase("60000.00", "10000.00", "40000.00", "10000.00")]
    public void The_parts_of_a_balance_lie_in_the_tiers_and_add_up_to_it(string balance, string first, string second, string third)
    {
        var parts = Tiers.Of(Three).PartsOf(Of(balance, Nzd));

        Assert.That(
            parts,
            Is.EqualTo(new[]
            {
                new TierPart(Of(first, Nzd), AnnualRate.Of(1.825m)), new TierPart(Of(second, Nzd), AnnualRate.Of(3.65m)), new TierPart(Of(third, Nzd), AnnualRate.Of(5.475m)),
            }));
        if (Of(balance, Nzd) > Money.Zero(Nzd))
        {
            Assert.That(parts.Aggregate(Money.Zero(Nzd), (sum, part) => sum + part.Part), Is.EqualTo(Of(balance, Nzd)));
        }
    }

    [TestCase("250.00", "250.00")]
    [TestCase("-250.00", "0.00")]
    [TestCase("0.00", "0.00")]
    public void With_one_tier_the_whole_balance_lies_in_it(string balance, string part) =>
        Assert.That(Tiers.Of(Tier(0m, 3.65m)).PartsOf(Of(balance, Nzd)), Is.EqualTo(new[] { new TierPart(Of(part, Nzd), AnnualRate.Of(3.65m)) }));

    [Test]
    public void The_parts_are_in_the_decimal_places_of_their_currency()
    {
        var inJpy = Tiers.Of(Tier(0m, 1m, Jpy), Tier(1000000m, 2m, Jpy)).PartsOf(Of("1500000", Jpy));
        var inKwd = Tiers.Of(Tier(0m, 1m, Kwd), Tier(1000.500m, 2m, Kwd)).PartsOf(Of("1000.501", Kwd));

        Assert.That(inJpy.Select(part => part.Part), Is.EqualTo(new[] { Of("1000000", Jpy), Of("500000", Jpy) }));
        Assert.That(inKwd.Select(part => part.Part), Is.EqualTo(new[] { Of("1000.500", Kwd), Of("0.001", Kwd) }));
    }

    [Test]
    public void A_balance_in_another_currency_is_a_mistake_of_the_caller() =>
        Assert.That(() => Tiers.Of(Three).PartsOf(Of("1.00", Usd)), Throws.ArgumentException);

    private static Tier Tier(decimal from, decimal rate, Currency? currency = null) => Core.Products.Domain.Tier.Of(Money.Of(from, currency ?? Nzd), AnnualRate.Of(rate));

    private static Tier[] Rising(int count) => [.. Enumerable.Range(0, count).Select(at => Tier(at * 100m, 1m))];

    private static Money Of(string amount, Currency currency) =>
        Money.TryRead(amount, currency, out var money) ? money : throw new ArgumentException($"'{amount}' is no amount in {currency.Code}.", nameof(amount));
}
