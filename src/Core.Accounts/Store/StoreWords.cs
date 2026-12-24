using MyBank.Core.Accounts.Domain;

namespace MyBank.Core.Accounts.Store;

/// <summary>The words of the tables of Core.Accounts, and their values (CL2 R4, "Tables"). The log and the operator routes write the same words.</summary>
public static class StoreWords
{
    private static readonly (NumberSeries Value, string Word)[] AllSeries = [(NumberSeries.Customer, "customer"), (NumberSeries.Account, "account")];

    public static string Of(CustomerKind kind) => kind.Word();

    public static string Of(NumberSeries series) => Word(AllSeries, series);

    public static CustomerKind CustomerKindOf(string word) => CustomerKinds.TryOf(word, out var kind) ? kind : throw IsNone(word, nameof(CustomerKind));

    public static NumberSeries NumberSeriesOf(string word) => Value(AllSeries, word);

    public static string Of(AccountState state) => state.Word();

    public static string Of(FreezeBlocks blocks) => blocks.Word();

    public static string Of(ProvedBooks books) => books.Word();

    public static AccountState AccountStateOf(string word) => AccountStates.TryOf(word, out var state) ? state : throw IsNone(word, nameof(AccountState));

    public static FreezeBlocks FreezeBlocksOf(string word) => FreezeBlocksWords.TryOf(word, out var blocks) ? blocks : throw IsNone(word, nameof(FreezeBlocks));

    public static ProvedBooks ProvedBooksOf(string word) => ProvedBooksWords.TryOf(word, out var books) ? books : throw IsNone(word, nameof(ProvedBooks));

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

        throw IsNone(word, typeof(T).Name);
    }

    private static InvalidOperationException IsNone(string word, string what) => new($"'{word}' is no {what} of the tables of Core.Accounts.");
}
