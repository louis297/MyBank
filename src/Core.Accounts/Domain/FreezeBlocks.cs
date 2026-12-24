namespace MyBank.Core.Accounts.Domain;

/// <summary>What an account freeze blocks (CL5 R13). None blocks credits alone.</summary>
public enum FreezeBlocks
{
    /// <summary>Money that leaves the account, and a hold on it.</summary>
    Debits,

    /// <summary>Money in both directions, and a hold.</summary>
    AllActivity,
}
