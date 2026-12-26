using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R7, PE2 R8, PE4 R4 and PE5 R4: what makes the content of a product.</summary>
public sealed class ProductContentTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");
    private static readonly DayCountWord Actual365 = DayCountWord.Of("actual365");
    private static readonly InterestGlAccounts Interest = new(GlAccountNumber.Of("5010-NZD"), GlAccountNumber.Of("2020-NZD"));
    private static readonly GlAccountNumber Tax = GlAccountNumber.Of("2030-NZD");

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
    public void One_that_pays_interest_has_a_tax_payable_that_is_neither_of_its_GL_accounts_of_interest_and_one_that_pays_none_has_none()
    {
        Assert.That(MakesWithTax(true, Actual365, OneTier(Nzd), Interest, Tax), Is.True);

        Assert.That(MakesWithTax(true, Actual365, OneTier(Nzd), Interest, null), Is.False, "interest with no tax payable");
        Assert.That(MakesWithTax(true, Actual365, OneTier(Nzd), Interest, Interest.Payable), Is.False, "the interest payable as the tax payable");
        Assert.That(MakesWithTax(true, Actual365, OneTier(Nzd), Interest, Interest.Expense), Is.False, "the interest expense as the tax payable");
        Assert.That(MakesWithTax(false, null, null, null, Tax), Is.False, "none with a tax payable");
    }

    [Test]
    public void One_that_pays_interest_and_one_that_pays_none_each_set_a_dormancy_period_or_none_and_two_with_other_periods_differ()
    {
        foreach (var of in new Func<DormancyPeriod?, ProductContent>[]
        {
            period => ProductContent.Of(ProductName.Of("Savings account"), Nzd, GlAccountNumber.Of("2010-NZD"), true, Actual365, OneTier(Nzd), Interest, Tax, period),
            period => ProductContent.Of(ProductName.Of("Corporate account"), Nzd, GlAccountNumber.Of("2010-NZD"), false, dormancyPeriod: period),
        })
        {
            var (one, same) = (of(DormancyPeriod.Of(365)), of(DormancyPeriod.Of(365)));
            Assert.That(one.DormancyPeriod, Is.EqualTo(DormancyPeriod.Of(365)));
            Assert.That(of(null).DormancyPeriod, Is.Null);
            Assert.That(one, Is.EqualTo(same));
            Assert.That(one, Is.Not.EqualTo(of(DormancyPeriod.Of(366))));
            Assert.That(one, Is.Not.EqualTo(of(null)));
        }
    }

    [Test]
    public void One_that_makes_none_throws() =>
        Assert.That(() => ProductContent.Of(ProductName.Of("Savings account"), Nzd, GlAccountNumber.Of("2010-NZD"), true, Actual365, OneTier(Nzd), Interest), Throws.ArgumentException);

    /// <summary>Whether it makes a content, with a tax payable when it pays interest.</summary>
    private static bool Makes(bool paysInterest, DayCountWord? dayCount, Tiers? tiers, InterestGlAccounts? interest) =>
        MakesWithTax(paysInterest, dayCount, tiers, interest, paysInterest ? Tax : null);

    private static bool MakesWithTax(bool paysInterest, DayCountWord? dayCount, Tiers? tiers, InterestGlAccounts? interest, GlAccountNumber? tax)
    {
        var isOne = ProductContent.TryOf(ProductName.Of("Savings account"), Nzd, GlAccountNumber.Of("2010-NZD"), paysInterest, dayCount, tiers, interest, tax, dormancyPeriod: null, out var content);
        Assert.That(content is not null, Is.EqualTo(isOne));
        if (content is not null)
        {
            Assert.That(
                (content.PaysInterest, content.DayCount, content.Tiers, content.InterestGlAccounts, content.TaxPayable), Is.EqualTo((paysInterest, dayCount, tiers, interest, tax)));
        }

        return isOne;
    }

    private static Tiers OneTier(Currency currency) => Tiers.Of(Tier.Of(Money.Zero(currency), AnnualRate.Of(3.65m)));
}
