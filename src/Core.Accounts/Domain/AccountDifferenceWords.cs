namespace MyBank.Core.Accounts.Domain;

/// <summary>The words of the things by which an account differs (CL6 R8, PE5 R8), as they are written on the wire.</summary>
public static class AccountDifferenceWords
{
    public static string Word(this AccountDifference difference) => difference switch
    {
        AccountDifference.NoAccount => "noAccount",
        AccountDifference.NoBalanceRow => "noBalanceRow",
        AccountDifference.GlAccount => "glAccount",
        AccountDifference.LineNumbers => "lineNumbers",
        AccountDifference.KeptBalance => "keptBalance",
        AccountDifference.AmountOnHold => "amountOnHold",
        AccountDifference.AccountState => "accountState",
        AccountDifference.AccountFreeze => "accountFreeze",
        AccountDifference.UnusedSince => "unusedSince",
        _ => throw new ArgumentOutOfRangeException(nameof(difference), difference, "There is no such difference."),
    };
}
