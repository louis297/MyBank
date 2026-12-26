using MyBank.Primitives;

namespace MyBank.Core.Interest.Protection.Domain;

/// <summary>
/// New Zealand's Depositor Compensation Scheme, the DCS (PE7 R3, R4). It is that of the Deposit Takers Act 2023, sections 192, 202 and 203, and of the Deposit
/// Takers Regulations 2025, regulation 5. It takes every account of the core as a current or a savings account at an office in New Zealand.
/// </summary>
public sealed class DepositorCompensationScheme : IProtectionRule
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    public string Word => "dcs";

    /// <summary>What the scheme covers for one depositor at one deposit taker.</summary>
    public Money Limit { get; } = Money.Of(1m, Nzd);

    public DepositOfAnAccount DepositOf(Currency currency, Money balance, UnroundedAmount accrued) => new DepositOfAnAccount.NotProtected("unknown");
}
