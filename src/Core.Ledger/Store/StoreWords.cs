using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Ledger.Store;

/// <summary>
/// The words of the tables of the ledger, and their values (CL1 R7, "Tables"). The health check and the operator routes write the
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

    public static string Of(CalendarMode mode) => Word(CalendarModes, mode);

    public static string Of(BusinessDateState state) => Word(BusinessDateStates, state);

    public static string Of(CloseRequestState state) => Word(CloseRequestStates, state);

    public static string Of(CloseRefusalReason reason) => Word(CloseRefusalReasons, reason);

    public static CalendarMode CalendarModeOf(string word) => Value(CalendarModes, word);

    public static BusinessDateState BusinessDateStateOf(string word) => Value(BusinessDateStates, word);

    public static CloseRequestState CloseRequestStateOf(string word) => Value(CloseRequestStates, word);

    public static CloseRefusalReason CloseRefusalReasonOf(string word) => Value(CloseRefusalReasons, word);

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
