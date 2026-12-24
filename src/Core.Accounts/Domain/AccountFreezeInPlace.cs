namespace MyBank.Core.Accounts.Domain;

/// <summary>The account freeze that an account has in place, as its balance row names it (CL5 R5).</summary>
/// <param name="Id">Its account freeze id.</param>
/// <param name="Blocks">What it blocks.</param>
public sealed record AccountFreezeInPlace(AccountFreezeId Id, FreezeBlocks Blocks);
