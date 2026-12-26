namespace MyBank.Core.Accounts.Domain;

/// <summary>A thing by which an account differs from its records (CL6 R8, PE5 R8), in the order in which they are given.</summary>
public enum AccountDifference
{
    /// <summary>Lines name the account id, and no account has it. No other is given with it.</summary>
    NoAccount,

    /// <summary>The account has no balance row. None of those below is given with it.</summary>
    NoBalanceRow,

    /// <summary>A line that names the account is against another GL account than the one that the account stands under.</summary>
    GlAccount,

    /// <summary>The number of the lines that name the account, or the highest of their line numbers, is not the last line number of its balance row.</summary>
    LineNumbers,

    /// <summary>The kept balance is not the balance of its lines.</summary>
    KeptBalance,

    /// <summary>The amount on hold is not the sum of the money of the account's holds in place.</summary>
    AmountOnHold,

    /// <summary>The state is not the one to which the account's last change of state went, or is not open when it has none.</summary>
    AccountState,

    /// <summary>The balance row names no account freeze while one is in place, or names one that is not in place, or more than one is in place.</summary>
    AccountFreeze,

    /// <summary>The date since which the account is unused is not the latest of the three dates of its records.</summary>
    UnusedSince,
}
