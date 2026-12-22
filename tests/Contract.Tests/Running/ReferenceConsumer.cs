using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json;

namespace MyBank.Contract.Tests;

/// <summary>The reference consumer does not take a page: the bank broke a rule of the feed (CH3 R34). It fails the test.</summary>
public sealed class PageRefusedException(string message) : Exception(message);

/// <summary>The entry ids that the reference consumers of one run hold, for all accounts of one bank.</summary>
public sealed class RunEntryIds
{
    private readonly ConcurrentDictionary<string, string> _accounts = new(StringComparer.Ordinal);

    /// <summary>The account whose consumer holds the id, or null.</summary>
    public string? HolderOf(string entryId) => _accounts.GetValueOrDefault(entryId);

    public bool TryHold(string entryId, string account) => _accounts.TryAdd(entryId, account);
}

/// <summary>The other side of a payment, as an entry gives it.</summary>
public sealed record ConsumerCounterparty(string Name, string Account);

/// <summary>An entry as the reference consumer keeps it: the fields it knows by their names, as they were written.</summary>
public sealed record ConsumerEntry(
    string EntryId,
    string Direction,
    string Amount,
    string Currency,
    string BookingDate,
    string ValueDate,
    string Kind,
    string? EndToEndId,
    ConsumerCounterparty? Counterparty,
    string? Reference,
    string? ReturnOf,
    string? ReturnReason)
{
    /// <summary>What the entry adds to the statement balance: a credit counts up, a debit down.</summary>
    public decimal Signed => Direction switch
    {
        "CRDT" => ConsumerPage.Number(Amount),
        "DBIT" => -ConsumerPage.Number(Amount),
        _ => throw new PageRefusedException($"the entry {EntryId} has the direction {Direction}"),
    };
}

/// <summary>A page as the reference consumer reads it.</summary>
public sealed record ConsumerPage(
    IReadOnlyList<ConsumerEntry> Entries,
    string Cursor,
    bool HasMore,
    string Balance,
    string Currency,
    string? CheckedDateTime)
{
    public static decimal Number(string text) => decimal.Parse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
}

/// <summary>
/// What one request got: a page; an error, with its status and its kind; or a failure, which is no response at all or
/// one that no bank wrote.
/// </summary>
public sealed record Pulled(HttpStatusCode? Status, string? Kind, ConsumerPage? Page, string Text)
{
    public override string ToString() => $"{(Status is { } status ? (int)status : "no response")} {Text}";
}

/// <summary>
/// The reference consumer (CH3 R34): a client that keeps the rules for a client to the letter (ADR 0006 point 23), for
/// one account. The bank is a function from a request to a response, so a made-up one and a real one look the same.
/// </summary>
public sealed class ReferenceConsumer(Func<HttpRequestMessage, Task<HttpResponseMessage>> bank, string account, RunEntryIds ids)
{
    public string Account { get; } = account;

    /// <summary>The entries it holds, in the order they came.</summary>
    public IReadOnlyList<ConsumerEntry> Entries => throw new NotImplementedException();

    /// <summary>The cursor it sends next, or null before its first page.</summary>
    public string? Cursor => throw new NotImplementedException();

    /// <summary>The last page it took, or null before its first.</summary>
    public ConsumerPage? LastPage => throw new NotImplementedException();

    /// <summary>
    /// One request with the cursor it holds, or with none at the first. With a page it stores the entries and the new
    /// cursor together. With an error or a failure it stores nothing.
    /// </summary>
    public Task<Pulled> Pull(int? limit = null) => throw new NotImplementedException($"{bank} {ids}");

    /// <summary>
    /// Asks again without a cursor, as at the first request, and holds the answer against what it stored. It stores
    /// nothing.
    /// </summary>
    public Task<Pulled> AskAgainFromTheStart() => throw new NotImplementedException();

    /// <summary>
    /// Asks again for every cursor it has held, and holds each answer against what it stored after that cursor. An error
    /// is refused too. It stores nothing. It gives back the pages, in the order of the cursors.
    /// </summary>
    public Task<IReadOnlyList<ConsumerPage>> AskAgainForAll() => throw new NotImplementedException();
}
