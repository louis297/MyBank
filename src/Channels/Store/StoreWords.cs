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

    public static Direction DirectionOf(string word) => word == "credit" ? Direction.Credit : Direction.Debit;

    public static EntryOrigin OriginOf(string word) => word == "movement" ? EntryOrigin.Movement : EntryOrigin.Undoing;

    public static MovementKind KindOf(string word) => word switch
    {
        "ordinary" => MovementKind.Ordinary,
        "interest" => MovementKind.Interest,
        _ => MovementKind.Tax,
    };
}
