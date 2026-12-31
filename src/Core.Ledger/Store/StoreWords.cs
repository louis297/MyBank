using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Ledger.Store;

/// <summary>
/// The words of the tables of the ledger, and their values (CL1 R7 and CL3 R6, "Tables"). The health check and the operator routes write the
/// same words.
/// </summary>
public static class StoreWords
{
    private static readonly (CalendarMode Value, string Word)[] CalendarModes =
        [(CalendarMode.RealCalendar, "realCalendar"), (CalendarMode.FastForward, "fastForward")];

    private static readonly (BusinessDateState Value, string Word)[] BusinessDateStates =
        [(BusinessDateState.Open, "open"), (BusinessDateState.Closing, "closing"), (BusinessDateState.Closed, "closed")];

    private static readonly (CloseRequestState Value, string Word)[] CloseRequestStates =
        [(CloseRequestState.Requested, "requested"), (CloseRequestState.Done, "done"), (CloseRequestState.Refused, "refused")];

    private static readonly (CloseRefusalReason Value, string Word)[] CloseRefusalReasons = [(CloseRefusalReason.NotDue, "notDue")];

    private static readonly (GlAccountType Value, string Word)[] GlAccountTypes =
    [
        (GlAccountType.Asset, "asset"), (GlAccountType.Liability, "liability"), (GlAccountType.Equity, "equity"), (GlAccountType.Income, "income"),
        (GlAccountType.Expense, "expense"),
    ];

    private static readonly (Side Value, string Word)[] Sides = [(Side.Debit, "debit"), (Side.Credit, "credit")];

    private static readonly (PostingKind Value, string Word)[] PostingKinds =
    [
        (PostingKind.Movement, "movement"), (PostingKind.Accrual, "accrual"), (PostingKind.Interest, "interest"), (PostingKind.Tax, "tax"),
        (PostingKind.Opening, "opening"),
    ];

    public static string Of(CalendarMode mode) => Word(CalendarModes, mode);

    public static string Of(BusinessDateState state) => Word(BusinessDateStates, state);

    public static string Of(CloseRequestState state) => Word(CloseRequestStates, state);

    public static string Of(CloseRefusalReason reason) => Word(CloseRefusalReasons, reason);

    public static string Of(GlAccountType type) => Word(GlAccountTypes, type);

    public static string Of(Side side) => Word(Sides, side);

    public static string Of(PostingKind kind) => Word(PostingKinds, kind);

    public static CalendarMode CalendarModeOf(string word) => Value(CalendarModes, word);

    public static BusinessDateState BusinessDateStateOf(string word) => Value(BusinessDateStates, word);

    public static CloseRequestState CloseRequestStateOf(string word) => Value(CloseRequestStates, word);

    public static CloseRefusalReason CloseRefusalReasonOf(string word) => Value(CloseRefusalReasons, word);

    public static GlAccountType GlAccountTypeOf(string word) => Value(GlAccountTypes, word);

    public static Side SideOf(string word) => Value(Sides, word);

    /// <summary>The kind of a posting. The database holds the word and not the list, so a word that the code does not know fails here.</summary>
    public static PostingKind PostingKindOf(string word) => Value(PostingKinds, word);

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

        throw new InvalidOperationException($"'{word}' is no {typeof(T).Name} of the ledger's tables.");
    }
}
