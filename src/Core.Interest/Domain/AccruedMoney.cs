using MyBank.Primitives;

namespace MyBank.Core.Interest.Domain;

/// <summary>The money of accrued interest (PE2 R20 and R22): what the GL holds of it, and what is paid. Both come of one rounding, half away from zero.</summary>
public static class AccruedMoney
{
    /// <summary>
    /// The GL amount of an accrual: the accrued interest after it, rounded, less the accrued interest before it, rounded. So the GL holds the rounded accrued
    /// interest of the account at every moment. It may be zero, or below it.
    /// </summary>
    public static Money OfAnAccrual(UnroundedAmount before, UnroundedAmount after) => throw new NotImplementedException();

    /// <summary>What an interest payment pays: the accrued interest rounded, or null when that is not above zero.</summary>
    public static Money? ToPay(UnroundedAmount accrued) => throw new NotImplementedException();
}
