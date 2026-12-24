namespace MyBank.Core.Accounts.Domain;

/// <summary>The words of the customer kinds (CL2 R5), in the tables, in the log and on the wire.</summary>
public static class CustomerKinds
{
    private static readonly (CustomerKind Kind, string Word)[] Words = [(CustomerKind.Person, "person"), (CustomerKind.Organisation, "organisation")];

    public static string Word(this CustomerKind kind) => Words.Single(pair => pair.Kind == kind).Word;

    /// <summary>The kind whose word this is, matched exactly, or false when there is none.</summary>
    public static bool TryOf(string? word, out CustomerKind kind)
    {
        foreach (var (its, text) in Words)
        {
            if (string.Equals(text, word, StringComparison.Ordinal))
            {
                kind = its;
                return true;
            }
        }

        kind = default;
        return false;
    }
}
