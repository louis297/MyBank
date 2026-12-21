using MyBank.Primitives;

namespace MyBank.Channels.Domain;

/// <summary>What the backend balance check found (CH2 R42).</summary>
public enum CheckResult
{
    /// <summary>The two balances are the same money.</summary>
    Agreed,

    /// <summary>The two balances differ. There is no tolerance.</summary>
    Differs,

    /// <summary>The backend's balance is in another currency than the feed's: no comparison.</summary>
    OtherCurrency,
}

/// <summary>The backend balance check (CH2 R42): the feed's last balance against the backend's balance.</summary>
public static class BalanceCheck
{
    public static CheckResult Compare(Money feedBalance, Money backendBalance) =>
        !feedBalance.Currency.Equals(backendBalance.Currency) ? CheckResult.OtherCurrency
        : feedBalance.Equals(backendBalance) ? CheckResult.Agreed
        : CheckResult.Differs;
}
