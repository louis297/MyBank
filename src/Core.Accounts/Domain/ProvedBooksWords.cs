namespace MyBank.Core.Accounts.Domain;

/// <summary>What a proof run says of the books (CL6 R9), and its words, in the tables, in the log, in the health check and on the wire.</summary>
public static class ProvedBooksWords
{
    private static readonly (ProvedBooks Books, string Word)[] Words = [(ProvedBooks.Agree, "agree"), (ProvedBooks.Differ, "differ")];

    public static string Word(this ProvedBooks books) => Words.Single(pair => pair.Books == books).Word;

    /// <summary>What the word says of the books, matched exactly, or false when there is no such word.</summary>
    public static bool TryOf(string? word, out ProvedBooks books)
    {
        foreach (var (its, text) in Words)
        {
            if (string.Equals(text, word, StringComparison.Ordinal))
            {
                books = its;
                return true;
            }
        }

        books = default;
        return false;
    }
}
