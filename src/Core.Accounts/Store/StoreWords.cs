using MyBank.Core.Accounts.Domain;

namespace MyBank.Core.Accounts.Store;

/// <summary>The words of the tables of Core.Accounts, and their values (CL2 R4, "Tables"). The operator routes and the log write the same words.</summary>
public static class StoreWords
{
    private static readonly (CustomerKind Value, string Word)[] CustomerKinds = [(CustomerKind.Person, "person"), (CustomerKind.Organisation, "organisation")];

    private static readonly (NumberSeries Value, string Word)[] AllSeries = [(NumberSeries.Customer, "customer"), (NumberSeries.Account, "account")];

    public static string Of(CustomerKind kind) => Word(CustomerKinds, kind);

    public static string Of(NumberSeries series) => Word(AllSeries, series);

    public static CustomerKind CustomerKindOf(string word) => Value(CustomerKinds, word);

    public static NumberSeries NumberSeriesOf(string word) => Value(AllSeries, word);

    private static string Word<T>((T Value, string Word)[] words, T value)
        where T : struct, Enum => words.Single(pair => EqualityComparer<T>.Default.Equals(pair.Value, value)).Word;

    /// <summary>The value of a word that a row holds, matched exactly. The database keeps the words.</summary>
    private static T Value<T>((T Value, string Word)[] words, string word)
        where T : struct, Enum
    {
        foreach (var (value, its) in words)
        {
            if (string.Equals(its, word, StringComparison.Ordinal))
            {
                return value;
            }
        }

        throw new InvalidOperationException($"'{word}' is no {typeof(T).Name} of the tables of Core.Accounts.");
    }
}
