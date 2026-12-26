using MyBank.Core.Interest.Protection.Domain;
using MyBank.Primitives;

namespace MyBank.Testing.Tests;

/// <summary>PE7 R13: the protection rule with which Testing composes the reads of the single customer view.</summary>
public sealed class ProtectionFixturesTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public async Task A_core_is_composed_with_the_rule_of_the_hosts_and_with_that_of_the_test_when_it_gives_one()
    {
        var shared = await TestRun.SharedDatabase();
        var customer = await shared.OpenCustomer();
        await shared.OpenAccountWith(Money.Of(300m, Nzd), customer);

        var ofTheHosts = await shared.SingleCustomerViews().Read(customer, CancellationToken.None);
        var ofTheTest = await shared.SingleCustomerViews(new Nothing()).Read(customer, CancellationToken.None);

        Assert.That((ofTheHosts?.Rule, ofTheHosts?.Limit, ofTheHosts?.View.Total), Is.EqualTo(("nzDcs", Money.Of(100_000m, Nzd), Money.Of(300m, Nzd))));
        Assert.That((ofTheTest?.Rule, ofTheTest?.Limit, ofTheTest?.View.Total), Is.EqualTo(("nothing", Money.Of(1m, Nzd), Money.Zero(Nzd))));
    }

    /// <summary>A rule that protects nothing.</summary>
    private sealed class Nothing : IProtectionRule
    {
        public string Word => "nothing";

        public Money Limit { get; } = Money.Of(1m, Nzd);

        public DepositOfAnAccount DepositOf(Currency currency, Money balance, UnroundedAmount accrued) => new DepositOfAnAccount.NotProtected("never");
    }
}
