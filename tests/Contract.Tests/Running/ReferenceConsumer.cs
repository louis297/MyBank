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
    private readonly List<ConsumerEntry> _entries = [];

    /// <summary>Every place it was at, the start first. The last is the one it is at.</summary>
    private readonly List<Place> _places = [new(Cursor: null, Index: 0, Balance: null)];

    private string? _currency;

    public string Account { get; } = account;

    /// <summary>The entries it holds, in the order they came.</summary>
    public IReadOnlyList<ConsumerEntry> Entries => _entries;

    /// <summary>The cursor it sends next, or null before its first page.</summary>
    public string? Cursor => _places[^1].Cursor;

    /// <summary>The last page it took, or null before its first.</summary>
    public ConsumerPage? LastPage { get; private set; }

    /// <summary>
    /// One request with the cursor it holds, or with none at the first. With a page it stores the entries and the new
    /// cursor together. With an error or a failure it stores nothing.
    /// </summary>
    public async Task<Pulled> Pull(int? limit = null)
    {
        var place = _places[^1];
        var pulled = await Ask(place.Cursor, limit);
        if (pulled.Page is not { } page)
        {
            return pulled;
        }

        CheckMoney(page, place.Balance);
        CheckNew(page);

        foreach (var entry in page.Entries)
        {
            if (!ids.TryHold(entry.EntryId, Account))
            {
                throw Refused($"the entry id {entry.EntryId} is held for {ids.HolderOf(entry.EntryId)}");
            }
        }

        _currency ??= page.Currency;
        _entries.AddRange(page.Entries);
        LastPage = page;
        place.Given(page.Entries.Count, limit);
        if (page.Cursor != place.Cursor)
        {
            _places.Add(new Place(page.Cursor, _entries.Count, ConsumerPage.Number(page.Balance)));
        }

        return pulled;
    }

    /// <summary>
    /// Asks again without a cursor, as at the first request, and holds the answer against what it stored. It stores
    /// nothing.
    /// </summary>
    public Task<Pulled> AskAgainFromTheStart() => AskAgain(_places[0]);

    /// <summary>
    /// Asks again for every cursor it has held, and holds each answer against what it stored after that cursor. An error
    /// is refused too. It stores nothing. It gives back the pages, in the order of the cursors.
    /// </summary>
    public async Task<IReadOnlyList<ConsumerPage>> AskAgainForAll()
    {
        var pages = new List<ConsumerPage>();
        foreach (var place in _places)
        {
            var pulled = await AskAgain(place);
            pages.Add(pulled.Page ?? throw Refused($"asked again for the cursor {place.Cursor ?? "of the start"}, it got {pulled}"));
        }

        return pages;
    }

    private async Task<Pulled> AskAgain(Place place)
    {
        var pulled = await Ask(place.Cursor, place.Limit);
        if (pulled.Page is not { } page)
        {
            return pulled;
        }

        var asked = $"asked again for the cursor {place.Cursor ?? "of the start"}";
        var stored = _entries.Skip(place.Index).ToList();
        if (page.Entries.Count < place.Longest)
        {
            throw Refused($"{asked}, it got {page.Entries.Count} entries, and {place.Longest} before");
        }

        foreach (var (now, before) in page.Entries.Zip(stored))
        {
            if (now != before)
            {
                throw Refused($"{asked}, it got {now}, and {before} before");
            }
        }

        var held = _entries.Select(entry => entry.EntryId).ToHashSet(StringComparer.Ordinal);
        if (page.Entries.Skip(stored.Count).FirstOrDefault(entry => held.Contains(entry.EntryId)) is { } again)
        {
            throw Refused($"{asked}, it got the entry {again.EntryId} at another place");
        }

        // What the balance was at the start is not told, but it follows from the first page.
        CheckMoney(page, place.Balance ?? _places.ElementAtOrDefault(1)?.Balance - stored.Take(place.Longest).Sum(entry => entry.Signed));
        return pulled;
    }

    private async Task<Pulled> Ask(string? cursor, int? limit)
    {
        // A cursor needs no escaping in a URL. It is sent as it was given.
        string[] query = [.. cursor is null ? [] : new[] { $"cursor={cursor}" }, .. limit is null ? [] : new[] { $"limit={limit}" }];
        var uri = $"/v1/accounts/{Account}/entries{(query.Length == 0 ? "" : "?")}{string.Join('&', query)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        HttpResponseMessage response;
        try
        {
            response = await bank(request);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
        {
            return new Pulled(null, null, null, error.Message);
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync();
            JsonDocument json;
            try
            {
                json = JsonDocument.Parse(text);
            }
            catch (JsonException)
            {
                return new Pulled(response.StatusCode, null, null, text);
            }

            using (json)
            {
                return response.StatusCode == HttpStatusCode.OK
                    ? new Pulled(response.StatusCode, null, PageOf(json.RootElement), text)
                    : new Pulled(response.StatusCode, Text(json.RootElement, "kind"), null, text);
            }
        }
    }

    /// <summary>The page is in the feed's currency, and its balance is the one before with its entries counted.</summary>
    private void CheckMoney(ConsumerPage page, decimal? before)
    {
        var currency = _currency ?? page.Currency;
        if (page.Currency != currency)
        {
            throw Refused($"a balance in {page.Currency}, and the first was in {currency}");
        }

        if (page.Entries.FirstOrDefault(entry => entry.Currency != currency) is { } other)
        {
            throw Refused($"the entry {other.EntryId} is in {other.Currency}, and the first balance was in {currency}");
        }

        if (before + page.Entries.Sum(entry => entry.Signed) is { } expected && ConsumerPage.Number(page.Balance) != expected)
        {
            throw Refused($"a statement balance of {page.Balance}, and the one before with the page's entries is {expected}");
        }
    }

    /// <summary>No entry has an id that is held, and what an entry returns is an entry before it, of the other direction.</summary>
    private void CheckNew(ConsumerPage page)
    {
        var known = _entries.ToDictionary(entry => entry.EntryId, StringComparer.Ordinal);
        foreach (var entry in page.Entries)
        {
            if (ids.HolderOf(entry.EntryId) is { } holder)
            {
                throw Refused($"the entry id {entry.EntryId} is held for {holder}");
            }

            if (entry.ReturnOf is { } returned)
            {
                if (!known.TryGetValue(returned, out var earlier))
                {
                    throw Refused($"the entry {entry.EntryId} returns {returned}, which is not held");
                }

                if (earlier.Direction == entry.Direction)
                {
                    throw Refused($"the entry {entry.EntryId} returns {returned}, which has the same direction");
                }
            }

            if (!known.TryAdd(entry.EntryId, entry))
            {
                throw Refused($"the entry id {entry.EntryId} is twice in the page");
            }
        }
    }

    private PageRefusedException Refused(string reason) => new($"{Account}: {reason}");

    private static ConsumerPage PageOf(JsonElement json)
    {
        var balance = json.GetProperty("statementBalance");
        return new ConsumerPage(
            [.. json.GetProperty("entries").EnumerateArray().Select(EntryOf)],
            Needed(json, "cursor"),
            json.GetProperty("hasMore").GetBoolean(),
            Needed(balance, "amount"),
            Needed(balance, "currency"),
            Text(json, "checkedDateTime"));
    }

    private static ConsumerEntry EntryOf(JsonElement json)
    {
        var amount = json.GetProperty("amount");
        return new ConsumerEntry(
            Needed(json, "entryId"),
            Needed(json, "direction"),
            Needed(amount, "amount"),
            Needed(amount, "currency"),
            Needed(json, "bookingDate"),
            Needed(json, "valueDate"),
            Needed(json, "kind"),
            Text(json, "endToEndId"),
            json.TryGetProperty("counterparty", out var other) ? new ConsumerCounterparty(Needed(other, "name"), Needed(other, "account")) : null,
            Text(json, "reference"),
            Text(json, "returnOf"),
            Text(json, "returnReason"));
    }

    private static string Needed(JsonElement json, string field) => json.GetProperty(field).GetString()!;

    private static string? Text(JsonElement json, string field) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(field, out var value) ? value.GetString() : null;

    /// <summary>
    /// A place that it was at: the cursor, how many entries it held there, and the statement balance there. The start has
    /// no cursor, and no page tells its balance.
    /// </summary>
    private sealed record Place(string? Cursor, int Index, decimal? Balance)
    {
        /// <summary>The most entries that a page from here has had, and the limit it was asked with.</summary>
        public int Longest { get; private set; }

        public int? Limit { get; private set; }

        public void Given(int entries, int? limit)
        {
            if (entries >= Longest)
            {
                (Longest, Limit) = (entries, limit);
            }
        }
    }
}
