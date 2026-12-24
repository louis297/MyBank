using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using static MyBank.Core.Ledger.Tests.Support.TrialBalanceText;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL6 R4: the totals of the trial balance, and on which side a balance stands.</summary>
public sealed class TrialBalanceRulesTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");

    [TestCase(GlAccountType.Asset, Side.Debit)]
    [TestCase(GlAccountType.Expense, Side.Debit)]
    [TestCase(GlAccountType.Liability, Side.Credit)]
    [TestCase(GlAccountType.Equity, Side.Credit)]
    [TestCase(GlAccountType.Income, Side.Credit)]
    public void A_balance_stands_on_the_side_that_raises_it(GlAccountType type, Side side) => Assert.That(Row("1", type, 0m, 10m).BalanceSide, Is.EqualTo(side));

    [Test]
    public void The_totals_are_of_the_lines_and_of_the_balances_of_each_side()
    {
        var balance = CurrencyTrialBalance.Of(
            Nzd, [Row("3", GlAccountType.Equity, 0m, 1000m), Row("1", GlAccountType.Asset, 1300m, 50m), Row("2", GlAccountType.Liability, 50m, 300m)]);

        Assert.That(Text(balance), Is.EqualTo(new[]
        {
            "NZD: 1350.00 = 1350.00, 1250.00 = 1250.00",
            "1: 1300.00 - 50.00 = 1250.00 debit",
            "2: 50.00 - 300.00 = 250.00 credit",
            "3: 0.00 - 1000.00 = 1000.00 credit",
        }));
        Assert.That(balance.IsBalanced, Is.True);
    }

    [Test]
    public void It_is_not_balanced_when_the_debits_are_not_the_credits()
    {
        var balance = CurrencyTrialBalance.Of(Nzd, [Row("1", GlAccountType.Asset, 25m, 0m)]);

        Assert.That(Text(balance)[0], Is.EqualTo("NZD: 25.00 ≠ 0.00, 25.00 ≠ 0.00"));
        Assert.That(balance.IsBalanced, Is.False);
    }

    [Test]
    public void A_balance_below_zero_stands_on_its_own_side()
    {
        var balance = CurrencyTrialBalance.Of(Nzd, [Row("1", GlAccountType.Asset, 0m, 40m), Row("2", GlAccountType.Equity, 40m, 0m)]);

        Assert.That(Text(balance), Is.EqualTo(new[] { "NZD: 40.00 = 40.00, -40.00 = -40.00", "1: 0.00 - 40.00 = -40.00 debit", "2: 40.00 - 0.00 = -40.00 credit" }));
    }

    [Test]
    public void With_no_GL_account_the_totals_are_zero_in_the_currency()
    {
        Assert.That(Text(CurrencyTrialBalance.Of(Nzd, [])), Is.EqualTo(new[] { "NZD: 0.00 = 0.00, 0.00 = 0.00" }));
        Assert.That(Text(CurrencyTrialBalance.Of(Currency.FromCode("JPY"), [])), Is.EqualTo(new[] { "JPY: 0 = 0, 0 = 0" }));
    }

    [Test]
    public void A_GL_account_in_another_currency_is_a_fault() =>
        Assert.That(() => CurrencyTrialBalance.Of(Nzd, [Row("1", GlAccountType.Asset, 1m, 1m), Row("2", GlAccountType.Asset, 1m, 1m, Usd)]), Throws.ArgumentException.With.Message.Contains("USD"));

    [Test]
    public void The_whole_is_balanced_when_each_currency_is_and_names_those_that_are_not()
    {
        var (nzd, usd) = (CurrencyTrialBalance.Of(Nzd, [Row("1", GlAccountType.Asset, 5m, 5m)]), CurrencyTrialBalance.Of(Usd, [Row("2", GlAccountType.Asset, 5m, 4m, Usd)]));

        Assert.That((TrialBalance.Of([nzd]).IsBalanced, TrialBalance.Of([]).IsBalanced, TrialBalance.Of([usd, nzd]).IsBalanced), Is.EqualTo((true, true, false)));
        Assert.That(TrialBalance.Of([nzd]).Unbalanced, Is.Empty);
        Assert.That(TrialBalance.Of([usd, nzd]).Unbalanced, Is.EqualTo(new[] { Usd }));
        Assert.That(TrialBalance.Of([usd, nzd]).Currencies.Select(its => its.Currency), Is.EqualTo(new[] { Nzd, Usd }), "in the order of the codes");
    }

    private static TrialBalanceRow Row(string number, GlAccountType type, decimal debits, decimal credits, Currency? currency = null)
    {
        var its = currency ?? Nzd;
        return new(GlAccountNumber.Of(number), new GlAccountContent(GlAccountName.Of("A name"), type, its, HasSubledger: false), Money.Of(debits, its), Money.Of(credits, its));
    }
}
