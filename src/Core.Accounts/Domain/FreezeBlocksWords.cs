namespace MyBank.Core.Accounts.Domain;

/// <summary>What an account freeze stands in the way of (CL5 R7), and its words (R13), in the tables, in the log and on the wire.</summary>
public static class FreezeBlocksWords
{
    private static readonly (FreezeBlocks Blocks, string Word)[] Words = [(FreezeBlocks.Debits, "debits"), (FreezeBlocks.AllActivity, "allActivity")];

    public static string Word(this FreezeBlocks blocks) => Words.Single(pair => pair.Blocks == blocks).Word;

    /// <summary>Whether it stands in the way of money that leaves the account. Every account freeze does.</summary>
    public static bool StopsMoneyThatLeaves(this FreezeBlocks blocks) => blocks is FreezeBlocks.Debits or FreezeBlocks.AllActivity;

    /// <summary>Whether it stands in the way of money that comes into the account.</summary>
    public static bool StopsMoneyThatComesIn(this FreezeBlocks blocks) => blocks is FreezeBlocks.AllActivity;

    /// <summary>What the word says is blocked, matched exactly, or false when there is no such word.</summary>
    public static bool TryOf(string? word, out FreezeBlocks blocks)
    {
        foreach (var (its, text) in Words)
        {
            if (string.Equals(text, word, StringComparison.Ordinal))
            {
                blocks = its;
                return true;
            }
        }

        blocks = default;
        return false;
    }
}
