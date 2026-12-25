using MyBank.Primitives;

namespace MyBank.Core.Interest.Domain;

/// <summary>The money of accrued interest (PE2 R20 and R22, PE6 R19): what the GL holds of it, what is paid, and what is written off. Each comes of one rounding, half away from zero.</summary>
public static class AccruedMoney
{
    /// <summary>
    /// The GL amount of an accrual or of an interest adjustment: the accrued interest after it, rounded, less the accrued interest before it, rounded. So the GL holds the rounded accrued
    /// interest of the account at every moment. It may be zero, or below it.
    /// </summary>
    public static Money OfAnAccrual(UnroundedAmount before, UnroundedAmount after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return Rounded(after) - Rounded(before);
    }

    /// <summary>What an interest payment pays: the accrued interest rounded, or null when that is not above zero.</summary>
    public static Money? ToPay(UnroundedAmount accrued)
    {
        ArgumentNullException.ThrowIfNull(accrued);
        var money = Rounded(accrued);
        return money > Money.Zero(money.Currency) ? money : null;
    }

    /// <summary>What an interest write-off gives up: the accrued interest rounded, without its sign, or null when that is not below zero.</summary>
    public static Money? ToWriteOff(UnroundedAmount accrued)
    {
        ArgumentNullException.ThrowIfNull(accrued);
        return ToPay(-accrued);
    }

    /// <summary>Whether an account with this accrued interest may be closed (PE2 R26): when it has none, or it rounds to zero.</summary>
    /// <param name="accrued">The accrued interest, or null when the account has had no accrual.</param>
    public static bool AllowsClosing(UnroundedAmount? accrued) => accrued is null || Rounded(accrued) == Money.Zero(accrued.Currency);

    /// <summary>What accrued interest rounds to.</summary>
    public static Money Rounded(UnroundedAmount accrued) => accrued.Round(RoundingMode.HalfAwayFromZero);
}
