namespace MyBank.Core.Accounts.Domain;

/// <summary>The words of the account states (CL5 R16), in the tables, in the log and on the wire.</summary>
public static class AccountStates
{
    private static readonly (AccountState State, string Word)[] Words = [(AccountState.Open, "open"), (AccountState.Dormant, "dormant"), (AccountState.Closed, "closed")];

    public static string Word(this AccountState state) => Words.Single(pair => pair.State == state).Word;

    /// <summary>The state whose word this is, matched exactly, or false when there is none.</summary>
    public static bool TryOf(string? word, out AccountState state)
    {
        foreach (var (its, text) in Words)
        {
            if (string.Equals(text, word, StringComparison.Ordinal))
            {
                state = its;
                return true;
            }
        }

        state = default;
        return false;
    }
}
