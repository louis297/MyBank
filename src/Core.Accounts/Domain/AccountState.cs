namespace MyBank.Core.Accounts.Domain;

/// <summary>What the bank has made of an account (CL5 R16).</summary>
public enum AccountState
{
    /// <summary>It takes everything that nothing else stands in the way of. An account is opened so.</summary>
    Open,

    /// <summary>It was set aside as not in use: money comes in, and none leaves.</summary>
    Dormant,

    /// <summary>It takes nothing, for good.</summary>
    Closed,
}
