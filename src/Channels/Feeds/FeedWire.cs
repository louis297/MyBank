using System.Globalization;
using System.Text.Json.Serialization;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Feeds;

/// <summary>
/// A page on the wire: the schema EntryPage of docs/contracts/v1/openapi.yaml, written by hand (CH3 R3 and R25). A field
/// that has no value is left out.
/// </summary>
internal sealed record EntryPageBody(
    IReadOnlyList<EntryBody> Entries,
    string Cursor,
    bool HasMore,
    MoneyBody StatementBalance,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CheckedDateTime)
{
    public static EntryPageBody Of(FeedPage page, DateTimeOffset? lastAgreedCheckAt) => new(
        [.. page.Entries.Select(EntryBody.Of)],
        Domain.Cursor.Write(page.After),
        page.HasMore,
        MoneyBody.Of(page.StatementBalance),
        lastAgreedCheckAt is { } at ? Instant(at) : null);

    /// <summary>An instant in UTC in whole seconds. The part of a second is cut off: a time that has not come is never given.</summary>
    private static string Instant(DateTimeOffset at) => at.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}

/// <summary>A statement entry on the wire: the schema Entry, with the fields that CH3 (R4), CH4 (R46) and CH5 (R32) fill.</summary>
internal sealed record EntryBody(
    string EntryId,
    string Direction,
    MoneyBody Amount,
    string BookingDate,
    string ValueDate,
    string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EndToEndId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CounterpartyBody? Counterparty,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reference,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReturnOf,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReturnReason)
{
    public static EntryBody Of(ServedEntry entry) => new(
        entry.EntryId,
        DirectionWord(entry.Direction),
        MoneyBody.Of(entry.Amount),
        entry.BookingDate.ToString(),
        entry.ValueDate.ToString(),
        KindWord(entry.Kind),
        entry.EndToEndId,
        entry.Counterparty is { } other ? new CounterpartyBody(other.Name, other.Account) : null,
        entry.Reference,
        entry.ReturnOf,
        entry.ReturnReason);

    /// <summary>ISO 20022's codes of the credit and debit indicator (R5).</summary>
    private static string DirectionWord(Direction direction) => direction switch
    {
        Backends.Port.Domain.Direction.Credit => "CRDT",
        Backends.Port.Domain.Direction.Debit => "DBIT",
        _ => throw new InvalidOperationException($"The contract has no direction {direction}."),
    };

    private static string KindWord(MovementKind kind) => kind switch
    {
        MovementKind.Ordinary => "ordinary",
        MovementKind.Interest => "interest",
        MovementKind.Tax => "tax",
        _ => throw new InvalidOperationException($"The contract has no kind {kind}."),
    };
}

/// <summary>The other side of a payment on the wire: the schema Counterparty.</summary>
internal sealed record CounterpartyBody(string Name, string Account);

/// <summary>An amount and its currency on the wire: the schema Money.</summary>
internal sealed record MoneyBody(string Amount, string Currency)
{
    public static MoneyBody Of(Money money) => new(money.ToString(), money.Currency.Code);
}
