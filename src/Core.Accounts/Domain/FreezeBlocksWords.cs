namespace MyBank.Core.Accounts.Domain;

/// <summary>The words of what an account freeze blocks (CL5 R13), in the tables, in the log and on the wire.</summary>
public static class FreezeBlocksWords
{
    private static readonly (FreezeBlocks Blocks, string Word)[] Words = [(FreezeBlocks.Debits, "debits"), (FreezeBlocks.AllActivity, "allActivity")];

    public static string Word(this FreezeBlocks blocks) => Words.Single(pair => pair.Blocks == blocks).Word;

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
