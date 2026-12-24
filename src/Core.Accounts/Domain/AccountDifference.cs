namespace MyBank.Core.Accounts.Domain;

/// <summary>A thing by which an account differs from its records (CL6 R8), in the order in which they are given.</summary>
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
}
