using MyBank.Primitives;

namespace MyBank.Core.Interest.Protection.Domain;

/// <summary>
/// New Zealand's Depositor Compensation Scheme, the DCS (PE7 R3, R4). It is that of the Deposit Takers Act 2023, sections 192, 202 and 203, and of the Deposit
/// Takers Regulations 2025, regulation 5. It takes every account of the core as a current or a savings account at an office in New Zealand.
/// </summary>
public sealed class DepositorCompensationScheme : IProtectionRule
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    public string Word => "nzDcs";

    /// <summary>What the scheme covers for one depositor at one deposit taker.</summary>
    public Money Limit { get; } = Money.Of(100_000m, Nzd);

    /// <summary>
    /// An account in NZD counts with its balance and with its accrued interest before tax, each when it is above zero: nothing is set off. The accrued interest
    /// is rounded to the minor unit, half away from zero, as an interest payment would round it. Neither the Act nor the regulations name a mode (R4).
    /// </summary>
    public DepositOfAnAccount DepositOf(Currency currency, Money balance, UnroundedAmount accrued)
    {
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentNullException.ThrowIfNull(balance);
        ArgumentNullException.ThrowIfNull(accrued);
        return currency.Equals(Nzd)
            ? new DepositOfAnAccount.Protected(WhenAboveZero(balance), WhenAboveZero(accrued.Round(RoundingMode.HalfAwayFromZero)))
            : new DepositOfAnAccount.NotProtected("foreignCurrency");
    }

    private static Money WhenAboveZero(Money money) => money > Money.Zero(Nzd) ? money : Money.Zero(Nzd);
}
