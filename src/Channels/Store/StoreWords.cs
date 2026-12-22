using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;

namespace MyBank.Channels.Store;

/// <summary>The three sets of words of channels.StatementEntry (CH2, "Tables"), and their values.</summary>
public static class StoreWords
{
    public static string Of(Direction direction) => direction == Direction.Credit ? "credit" : "debit";

    public static string Of(EntryOrigin origin) => origin == EntryOrigin.Movement ? "movement" : "undoing";

    public static string Of(MovementKind kind) => kind switch
    {
        MovementKind.Ordinary => "ordinary",
        MovementKind.Interest => "interest",
        _ => "tax",
    };

    public static Direction DirectionOf(string word) => word switch
    {
        "credit" => Direction.Credit,
        "debit" => Direction.Debit,
        _ => throw Unknown(word),
    };

    public static EntryOrigin OriginOf(string word) => word switch
    {
        "movement" => EntryOrigin.Movement,
        "undoing" => EntryOrigin.Undoing,
        _ => throw Unknown(word),
    };

    public static MovementKind KindOf(string word) => word switch
    {
        "ordinary" => MovementKind.Ordinary,
        "interest" => MovementKind.Interest,
        "tax" => MovementKind.Tax,
        _ => throw Unknown(word),
    };

    /// <summary>The database keeps the words (CH2, "Tables"), so another one is a fault and is not guessed at (CH3 R5).</summary>
    private static InvalidOperationException Unknown(string word) => new($"'{word}' is no word of channels.StatementEntry.");
}
