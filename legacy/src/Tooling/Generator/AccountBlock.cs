namespace MyBank.Legacy.Tooling;

/// <summary>
/// MG6 R14: what a blocked account refuses: the word a plan has for it, and Fineract's command for it, which is also
/// the name of its field in an account's <c>subStatus</c> (LG6 R72).
/// </summary>
public sealed record AccountBlock(string Word, string Command)
{
    public static readonly AccountBlock All = new("all", "block");

    public static readonly AccountBlock Debits = new("debits", "blockDebit");

    public static readonly AccountBlock Credits = new("credits", "blockCredit");

    /// <summary>The three, in the order in which a draw names them.</summary>
    public static readonly IReadOnlyList<AccountBlock> Three = [All, Debits, Credits];
}
