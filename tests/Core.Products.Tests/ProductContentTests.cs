using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R7 and PE2 R8: what makes the content of a product.</summary>
public sealed class ProductContentTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");
    private static readonly DayCountWord Actual365 = DayCountWord.Of("actual365");
    private static readonly InterestGlAccounts Interest = new(GlAccountNumber.Of("5010-NZD"), GlAccountNumber.Of("2020-NZD"));

    [Test]
    public void One_that_pays_interest_has_a_day_count_tiers_in_its_currency_and_GL_accounts_of_interest_and_one_that_pays_none_has_none_of_them()
    {
        Assert.That(Makes(true, Actual365, OneTier(Nzd), Interest), Is.True);
        Assert.That(Makes(false, null, null, null), Is.True);

        Assert.That(Makes(true, null, OneTier(Nzd), Interest), Is.False, "interest with no day count");
        Assert.That(Makes(true, Actual365, null, Interest), Is.False, "interest with no tiers");
        Assert.That(Makes(true, Actual365, OneTier(Usd), Interest), Is.False, "interest with tiers in another currency");
        Assert.That(Makes(true, Actual365, OneTier(Nzd), null), Is.False, "interest with no GL accounts of interest");
        Assert.That(Makes(false, Actual365, null, null), Is.False, "none with a day count");
        Assert.That(Makes(false, null, OneTier(Nzd), null), Is.False, "none with tiers");
        Assert.That(Makes(false, null, null, Interest), Is.False, "none with GL accounts of interest");
    }

    [Test]
    public void One_that_makes_none_throws() =>
        Assert.That(() => ProductContent.Of(ProductName.Of("Savings account"), Nzd, GlAccountNumber.Of("2010-NZD"), true, Actual365, OneTier(Nzd)), Throws.ArgumentException);

    private static bool Makes(bool paysInterest, DayCountWord? dayCount, Tiers? tiers, InterestGlAccounts? interest)
    {
        var isOne = ProductContent.TryOf(ProductName.Of("Savings account"), Nzd, GlAccountNumber.Of("2010-NZD"), paysInterest, dayCount, tiers, interest, out var content);
        Assert.That(content is not null, Is.EqualTo(isOne));
        if (content is not null)
        {
            Assert.That((content.PaysInterest, content.DayCount, content.Tiers, content.InterestGlAccounts), Is.EqualTo((paysInterest, dayCount, tiers, interest)));
        }

        return isOne;
    }

    private static Tiers OneTier(Currency currency) => Tiers.Of(Tier.Of(Money.Zero(currency), AnnualRate.Of(3.65m)));
}
