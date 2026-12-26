using MyBank.Core.Interest.Protection.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>
/// A second protection rule, of the tests' own (PE7 R13): another currency, another limit, and accrued interest that does not count. It shows that nothing but
/// the rule knows a scheme.
/// </summary>
public sealed class FlatProtectionRule : IProtectionRule
{
    private static readonly Currency Usd = Currency.FromCode("USD");

    public string Word => "flat";

    public Money Limit { get; } = Money.Of(500m, Usd);

    public DepositOfAnAccount DepositOf(Currency currency, Money balance, UnroundedAmount accrued)
    {
        var nothing = Money.Zero(Usd);
        return currency.Equals(Usd)
            ? new DepositOfAnAccount.Protected(balance > nothing ? balance : nothing, nothing)
            : new DepositOfAnAccount.NotProtected("notUsd");
    }
}

/// <summary>A protection rule that gives this deposit for any account, right or wrong (PE7 R2).</summary>
public sealed class ProtectionRuleOfATest(Money limit, DepositOfAnAccount deposit) : IProtectionRule
{
    public string Word => "ofATest";

    public Money Limit => limit;

    public DepositOfAnAccount DepositOf(Currency currency, Money balance, UnroundedAmount accrued) => deposit;
}
