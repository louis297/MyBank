using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R7: what makes the content of a product.</summary>
public sealed class ProductContentTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");
    private static readonly DayCountWord Actual365 = DayCountWord.Of("actual365");

    [Test]
    public void One_that_pays_interest_has_a_day_count_and_tiers_in_its_currency_and_one_that_pays_none_has_neither()
    {
        Assert.That(Makes(true, Actual365, OneTier(Nzd)), Is.True);
        Assert.That(Makes(false, null, null), Is.True);

        Assert.That(Makes(true, null, OneTier(Nzd)), Is.False, "interest with no day count");
        Assert.That(Makes(true, Actual365, null), Is.False, "interest with no tiers");
        Assert.That(Makes(true, Actual365, OneTier(Usd)), Is.False, "interest with tiers in another currency");
        Assert.That(Makes(false, Actual365, null), Is.False, "none with a day count");
        Assert.That(Makes(false, null, OneTier(Nzd)), Is.False, "none with tiers");
    }

    [Test]
    public void One_that_makes_none_throws() =>
        Assert.That(() => ProductContent.Of(ProductName.Of("Savings account"), Nzd, GlAccountNumber.Of("2010-NZD"), true), Throws.ArgumentException);

    private static bool Makes(bool paysInterest, DayCountWord? dayCount, Tiers? tiers)
    {
        var isOne = ProductContent.TryOf(ProductName.Of("Savings account"), Nzd, GlAccountNumber.Of("2010-NZD"), paysInterest, dayCount, tiers, out var content);
        Assert.That(content is not null, Is.EqualTo(isOne));
        if (content is not null)
        {
            Assert.That((content.PaysInterest, content.DayCount, content.Tiers), Is.EqualTo((paysInterest, dayCount, tiers)));
        }

        return isOne;
    }

    private static Tiers OneTier(Currency currency) => Tiers.Of(Tier.Of(Money.Zero(currency), AnnualRate.Of(3.65m)));
}
