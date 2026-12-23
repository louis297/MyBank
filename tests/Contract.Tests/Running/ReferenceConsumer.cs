using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>The reference consumer does not take a page: the bank broke a rule of the feed (CH3 R34). It fails the test.</summary>
public sealed class PageRefusedException(string message) : Exception(message);

/// <summary>The reference consumer does not take an answer: the bank broke a rule of a payment instruction (CH4 R53). It fails the test.</summary>
public sealed class AnswerRefusedException(string message) : Exception(message);

/// <summary>The entry ids, the payment ids and the statement ids that the reference consumers of one run hold, for all accounts of one bank.</summary>
public sealed class RunIds
{
    private readonly ConcurrentDictionary<string, string> _accounts = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (string Account, string InstructionId)> _payments = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (string Account, string Date)> _statements = new(StringComparer.Ordinal);

    /// <summary>The account whose consumer holds the id, or null.</summary>
    public string? HolderOf(string entryId) => _accounts.GetValueOrDefault(entryId);

    public bool TryHold(string entryId, string account) => _accounts.TryAdd(entryId, account);

    /// <summary>Holds the payment id for an instruction. Gives back the instruction it is held for: this one, or another.</summary>
    public (string Account, string InstructionId) HoldPayment(string paymentId, string account, string instructionId) =>
        _payments.GetOrAdd(paymentId, (account, instructionId));

    /// <summary>Holds the statement id for a date of an account. Gives back what it is held for: this, or another.</summary>
    public (string Account, string Date) HoldStatement(string statementId, string account, string date) =>
        _statements.GetOrAdd(statementId, (account, date));
}

/// <summary>The other side of a payment, as an entry gives it.</summary>
public sealed record ConsumerCounterparty(string Name, string Account);

/// <summary>An instruction of either kind as the reference consumer sends it. The two kinds share their instruction ids.</summary>
public abstract record ConsumerSending(string InstructionId)
{
    /// <summary>The last part of the path that takes an instruction of this kind.</summary>
    public abstract string Route { get; }

    /// <summary>The body of the request, by the schema that the description has for the route.</summary>
    public abstract byte[] Body();
}

/// <summary>A return instruction: its id, and the entry id of the inward payment's credit entry (CH6 R38).</summary>
public sealed record ConsumerReturnInstruction(string InstructionId, string ReturnOf) : ConsumerSending(InstructionId)
{
    public override string Route => "return-instructions";

    public override byte[] Body() => JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["instructionId"] = InstructionId, ["returnOf"] = ReturnOf });
}

/// <summary>
/// A payment instruction as the reference consumer sends it: its id, its amount as it is written, the payee, and the
/// reference or none.
/// </summary>
public sealed record ConsumerInstruction(string InstructionId, string Amount, string Currency, ConsumerCounterparty Payee, string? Reference) : ConsumerSending(InstructionId)
{
    public override string Route => "payment-instructions";

    public override byte[] Body()
    {
        var json = new JsonObject
        {
            ["instructionId"] = InstructionId,
            ["amount"] = new JsonObject { ["amount"] = Amount, ["currency"] = Currency },
            ["payee"] = new JsonObject { ["name"] = Payee.Name, ["account"] = Payee.Account },
        };
        if (Reference is not null)
        {
            json["reference"] = Reference;
        }

        return JsonSerializer.SerializeToUtf8Bytes(json);
    }
}

/// <summary>The answer to an instruction, as it was written.</summary>
public sealed record ConsumerAnswer(string PaymentId, string Answer, string? RejectionReason);

/// <summary>What sending an instruction got: an answer; an error, with its status and its kind; or a failure.</summary>
public sealed record Sent(HttpStatusCode? Status, string? Kind, ConsumerAnswer? Answer, string Text)
{
    public override string ToString() => $"{(Status is { } status ? (int)status : "no response")} {Text}";
}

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
/// one account. The bank is a function from a request to a response, so a made-up one and a real one look the same. It
/// also sends the payment instructions and the return instructions of its account (CH4 R53, CH6 R38). One that is told that
/// it only reads knows none of them, and holds an entry to the rules that need no instruction (CH4 R54, CH6 R40). It knows an
/// inward payment, a payment that came back, and an inward payment that went back (CH5 R36, CH6 R39). It presents one
/// secret with every request, and may be given another while it lives (CH7 R38). It also reads the end-of-day statements of
/// its account, and holds each to the entries and the balances that it pulled (CH8 R32).
/// </summary>
public sealed class ReferenceConsumer(
    Func<HttpRequestMessage, Task<HttpResponseMessage>> bank, string account, string secret, RunIds ids, bool onlyReads = false)
{
    private const string Accepted = "accepted";
    private const string Rejected = "rejected";

    /// <summary>The instructions that the bank may have taken, by their ids, each with its answer once it has one.</summary>
    private readonly Dictionary<string, (ConsumerSending Instruction, ConsumerAnswer? Answer)> _instructions = new(StringComparer.Ordinal);

    private readonly List<ConsumerEntry> _entries = [];

    /// <summary>
    /// The statements it holds, by their dates, each with how many of the feed's entries come before its end. That is not
    /// known of a statement with no entry, when the one before it is not held.
    /// </summary>
    private readonly Dictionary<string, (ConsumerStatement Statement, int? End)> _statements = new(StringComparer.Ordinal);

    /// <summary>Every place it was at, the start first. The last is the one it is at.</summary>
    private readonly List<Place> _places = [new(Cursor: null, Index: 0, Balance: null)];

    private string _secret = secret;
    private string? _currency;

    public string Account { get; } = account;

    /// <summary>The entries it holds, in the order they came.</summary>
    public IReadOnlyList<ConsumerEntry> Entries => _entries;

    /// <summary>The cursor it sends next, or null before its first page.</summary>
    public string? Cursor => _places[^1].Cursor;

    /// <summary>The last page it took, or null before its first.</summary>
    public ConsumerPage? LastPage { get; private set; }

    /// <summary>The answer it holds for an instruction id, or null.</summary>
    public ConsumerAnswer? AnswerTo(string instructionId) => _instructions.GetValueOrDefault(instructionId).Answer;

    /// <summary>
    /// Gives it the secret of another credential of the same corporate customer. It presents that one from its next request
    /// on, and holds everything it held.
    /// </summary>
    public void GiveSecret(string another) => _secret = another;

    /// <summary>The instruction ids of the accepted instructions that no entry carries yet. A test waits until there is none.</summary>
    public IReadOnlyList<string> AcceptedWithNoEntry =>
        [.. _instructions.Where(held => held.Value.Answer?.Answer == Accepted).Select(held => held.Key).Where(id => DebitOf(_entries, id) is null)];

    /// <summary>The instructions it holds that have come back, by their ids, each with its return reason (CH5 R36).</summary>
    public IReadOnlyDictionary<string, string> CameBack => _entries
        .Where(entry => entry is { Direction: "CRDT", ReturnReason: not null, EndToEndId: { } id } && _instructions.ContainsKey(id))
        .ToDictionary(entry => entry.EndToEndId!, entry => entry.ReturnReason!, StringComparer.Ordinal);

    /// <summary>
    /// The inward payments it holds that have gone back, by the ids of their credit entries, each with its return reason and
    /// with the id of the return instruction that sent it, or none (CH6 R39).
    /// </summary>
    public IReadOnlyDictionary<string, (string Reason, string? InstructionId)> WentBack => _entries
        .Where(entry => entry is { Direction: "DBIT", ReturnReason: not null })
        .ToDictionary(entry => entry.ReturnOf!, entry => (entry.ReturnReason!, entry.EndToEndId), StringComparer.Ordinal);

    /// <summary>
    /// Sends an instruction for its account, and holds the answer together with the instruction. After an error or a
    /// failure it holds what it held, and the same instruction can be sent again. The body may be given: the same
    /// instruction, written another way.
    /// </summary>
    public async Task<Sent> Send(ConsumerSending instruction, byte[]? body = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/accounts/{Account}/{instruction.Route}");
        request.Content = new ByteArrayContent(body ?? instruction.Body());
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var (status, _, text, json) = await Exchange(request);
        using (json)
        {
            var kind = status == HttpStatusCode.OK || json is null ? null : Text(json.RootElement, "kind");
            if (status is null or HttpStatusCode.OK || (int)status >= 500)
            {
                // The bank may have taken it, whatever became of the answer. With a status of 4xx it has not.
                _instructions.TryAdd(instruction.InstructionId, (instruction, null));
            }

            if (status != HttpStatusCode.OK || json is null)
            {
                return new Sent(status, kind, null, text);
            }

            var answer = new ConsumerAnswer(Needed(json.RootElement, "paymentId"), Needed(json.RootElement, "answer"), Text(json.RootElement, "rejectionReason"));
            Hold(instruction, answer);
            return new Sent(status, null, answer, text);
        }
    }

    /// <summary>Holds an answer with its instruction, when it is one that the bank may give (CH4 R53).</summary>
    private void Hold(ConsumerSending instruction, ConsumerAnswer answer)
    {
        var id = instruction.InstructionId;
        var (held, before) = _instructions[id];
        if (!IsSame(held, instruction))
        {
            throw NoAnswer(id, $"{instruction} was answered {answer}, and the instruction id is held for {held}");
        }

        if (before is not null && answer != before)
        {
            throw NoAnswer(id, $"it was answered {answer}, and {before} before");
        }

        if (answer.Answer is not (Accepted or Rejected) || (answer.Answer == Rejected) != (answer.RejectionReason is not null))
        {
            throw NoAnswer(id, $"it was answered {answer}: a rejection has a reason, and nothing else has one");
        }

        if (answer.Answer == Rejected && DebitOf(_entries, id) is { } entry)
        {
            throw NoAnswer(id, $"it was answered {answer}, and the entry {entry.EntryId} carries its id");
        }

        if (ids.HoldPayment(answer.PaymentId, Account, id) is var holder && holder != (Account, id))
        {
            throw NoAnswer(id, $"the payment id {answer.PaymentId} is held for {holder.InstructionId} of {holder.Account}");
        }

        _instructions[id] = (held, answer);
    }

    private AnswerRefusedException NoAnswer(string instructionId, string reason) => new($"{Account}, {instructionId}: {reason}");

    /// <summary>Whether two instructions have one content. An amount is compared as a number, however it is written.</summary>
    private static bool IsSame(ConsumerSending one, ConsumerSending other) => (one, other) is (ConsumerInstruction payment, ConsumerInstruction same)
        ? payment with { Amount = "" } == same with { Amount = "" } && ConsumerPage.Number(payment.Amount) == ConsumerPage.Number(same.Amount)
        : one == other;

    /// <summary>The debit entry with the end-to-end id: that of a payment instruction, or that of a return instruction.</summary>
    private static ConsumerEntry? DebitOf(IEnumerable<ConsumerEntry> entries, string endToEndId) =>
        entries.FirstOrDefault(entry => entry.Direction == "DBIT" && entry.EndToEndId == endToEndId);

    /// <summary>
    /// A debit entry that carries an end-to-end id is the only debit entry that does; and it is of an instruction that this
    /// consumer sent, that it does not hold as rejected, and that says the same (CH4 R53, CH6 R39). An instruction with no
    /// answer yet may have its entry already.
    /// </summary>
    private void CheckPayments(ConsumerPage page)
    {
        for (var at = 0; at < page.Entries.Count; at++)
        {
            var entry = page.Entries[at];
            if (entry is not { Direction: "DBIT", EndToEndId: { } id })
            {
                continue;
            }

            if (DebitOf(_entries.Concat(page.Entries.Take(at)), id) is { } earlier)
            {
                throw Refused($"the entry {entry.EntryId} carries the end-to-end id {id}, and so does {earlier.EntryId}");
            }

            if (onlyReads)
            {
                continue;
            }

            if (!_instructions.TryGetValue(id, out var held))
            {
                throw Refused($"the entry {entry.EntryId} carries the end-to-end id {id}, which was never sent");
            }

            if (held.Answer?.Answer == Rejected)
            {
                throw Refused($"the entry {entry.EntryId} carries the end-to-end id {id}, which was rejected");
            }

            if (held.Instruction is ConsumerReturnInstruction back && entry.ReturnReason is not null)
            {
                if (entry.ReturnOf != back.ReturnOf)
                {
                    throw Refused($"the entry {entry} is of the instruction {back}, and returns something else");
                }

                continue;
            }

            if (held.Instruction is not ConsumerInstruction sent || entry.ReturnOf is not null || entry.Currency != sent.Currency || ConsumerPage.Number(entry.Amount) != ConsumerPage.Number(sent.Amount)
                || entry.Counterparty != sent.Payee || entry.Reference != sent.Reference)
            {
                throw Refused($"the entry {entry} is of the instruction {held.Instruction}, and says something else");
            }
        }
    }

    /// <summary>
    /// The rules of an inward payment, of a payment that came back, and of an inward payment that went back (CH5 R36, CH6 R39),
    /// none of which needs an instruction. What an entry returns is there, and of the other direction: <see cref="CheckNew"/>
    /// has seen that.
    /// </summary>
    private void CheckClearing(ConsumerPage page)
    {
        var known = _entries.Concat(page.Entries).ToDictionary(entry => entry.EntryId, StringComparer.Ordinal);
        var back = _entries.Where(entry => entry.ReturnReason is not null).Select(entry => entry.ReturnOf!).ToHashSet(StringComparer.Ordinal);
        foreach (var entry in page.Entries)
        {
            if (entry.ReturnReason is not { } reason)
            {
                if (entry is { Direction: "CRDT", ReturnOf: null, EndToEndId: { } id })
                {
                    throw Refused($"the entry {entry.EntryId} is a credit that returns nothing, and carries the end-to-end id {id}");
                }

                continue;
            }

            if (entry.ReturnOf is not { } returned)
            {
                throw Refused($"the entry {entry.EntryId} has the return reason {reason}, and returns nothing");
            }

            var earlier = known[returned];
            var isACredit = entry.Direction == "CRDT";
            if (isACredit && earlier is not { EndToEndId: not null, ReturnOf: null })
            {
                throw Refused($"the entry {entry.EntryId} has the return reason {reason}, and is no credit that returns the debit of a payment");
            }

            if (!isACredit && earlier is not { Counterparty: not null, ReturnOf: null })
            {
                throw Refused($"the entry {entry.EntryId} has the return reason {reason}, and is no debit that returns the credit of an inward payment");
            }

            // The end-to-end id of a debit that sends an inward payment back is that of its own instruction, or none.
            if (ConsumerPage.Number(entry.Amount) != ConsumerPage.Number(earlier.Amount)
                || (isACredit && entry.EndToEndId != earlier.EndToEndId) || entry.Counterparty != earlier.Counterparty || entry.Reference != earlier.Reference)
            {
                throw Refused($"the entry {entry} sends back {earlier}, and says something else");
            }

            if (!back.Add(returned))
            {
                throw Refused($"the entry {entry.EntryId} sends back {returned}, which {(isACredit ? "has come" : "has gone")} back already");
            }
        }
    }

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
        CheckPayments(page);
        CheckClearing(page);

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

    /// <summary>The statement that it holds of a date, or null.</summary>
    public ConsumerStatement? StatementOf(string date) => _statements.GetValueOrDefault(date).Statement;

    /// <summary>
    /// Asks for the statement of its account for a date, written yyyy-MM-dd (CH8 R32). With a statement it stores it under
    /// the date, or holds it against the one it has. With an error or a failure it stores nothing.
    /// </summary>
    public async Task<Stated> AskStatement(string date)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/v1/accounts/{Account}/statements/{date}");
        var (status, body, text, json) = await Exchange(request);
        using (json)
        {
            if (status != HttpStatusCode.OK || ConsumerStatement.Read(body, reason => NoStatement(date, reason)) is not { } statement)
            {
                return new Stated(status, json is null ? null : Text(json.RootElement, "kind"), null, body, text);
            }

            if (_statements.TryGetValue(date, out var held))
            {
                return statement.SaysTheSameAs(held.Statement)
                    ? new Stated(status, null, statement, body, text)
                    : throw NoStatement(date, $"asked again, it got {text}, and {held.Statement} before");
            }

            var end = CheckStatement(date, statement);
            if (ids.HoldStatement(statement.StatementId, Account, date) is var holder && holder != (Account, date))
            {
                throw NoStatement(date, $"the statement id {statement.StatementId} is held for {holder.Date} of {holder.Account}");
            }

            _statements.Add(date, (statement, end));
            return new Stated(status, null, statement, body, text);
        }
    }

    /// <summary>
    /// Holds a statement to what was pulled of the feed and to the statement of the date before, when that is held (CH8 R32).
    /// Gives back how many of the feed's entries come before its end, when that is known.
    /// </summary>
    private int? CheckStatement(string date, ConsumerStatement statement)
    {
        var currency = _currency ?? statement.Currency;
        string[] currencies = [statement.Currency, statement.Opening.Currency, statement.Closing.Currency, .. statement.Entries.Select(stated => stated.Entry.Currency)];
        if (currencies.FirstOrDefault(one => one != currency) is { } other)
        {
            throw NoStatement(date, $"an amount in {other}, and the feed is in {currency}");
        }

        (ConsumerStatement Statement, int? End)? before = _statements.TryGetValue(DayBefore(date), out var held) ? held : null;
        if (before is { } previous && previous.Statement.Closing.Signed != statement.Opening.Signed)
        {
            throw NoStatement(date, $"an opening balance of {statement.Opening}, and the date before closed with {previous.Statement.Closing}");
        }

        var expected = statement.Opening.Signed + statement.Entries.Sum(stated => stated.Entry.Signed);
        var end = before?.End;
        foreach (var stated in statement.Entries)
        {
            end = CheckStated(date, stated, end) + 1;
        }

        if (statement.Closing.Signed != expected)
        {
            throw NoStatement(date, $"a closing balance of {statement.Closing}, and the opening balance with the entries is {expected}");
        }

        if (end is { } count && BalanceAfter(count) is { } balance && balance != statement.Closing.Signed)
        {
            throw NoStatement(date, $"a closing balance of {statement.Closing}, and the feed's balance there is {balance}");
        }

        return end;
    }

    /// <summary>
    /// An entry of a statement is one that is held, says the same, and is the next of the feed after the one before it, when
    /// that is known. Gives back its place in the feed.
    /// </summary>
    private int CheckStated(string date, ConsumerStatedEntry stated, int? next)
    {
        var entry = stated.Entry;
        var at = _entries.FindIndex(one => one.EntryId == entry.EntryId);
        if (at < 0)
        {
            throw NoStatement(date, $"the entry {entry.EntryId}, which is not held");
        }

        if (_entries[at] != entry)
        {
            throw NoStatement(date, $"the entry {entry}, and the feed gave {_entries[at]}");
        }

        if (next is { } place && at != place)
        {
            throw NoStatement(date, $"the entry {entry.EntryId}, and the next of the feed is {(place < _entries.Count ? _entries[place].EntryId : "not held")}");
        }

        if (string.CompareOrdinal(entry.BookingDate, date) > 0)
        {
            throw NoStatement(date, $"the entry {entry.EntryId}, which is booked on {entry.BookingDate}");
        }

        // An entry by which the bank took one of its own back returns something, and has no return reason.
        if (stated.IsReversal != entry is { ReturnOf: not null, ReturnReason: null })
        {
            throw NoStatement(date, $"the entry {entry} {(stated.IsReversal ? "has" : "lacks")} the reversal indicator");
        }

        return at;
    }

    /// <summary>The feed's statement balance after so many entries, worked out from a page, or null before the first page.</summary>
    private decimal? BalanceAfter(int count) => _places.FirstOrDefault(place => place.Balance is not null) is { } known
        ? known.Balance - _entries.Take(known.Index).Sum(entry => entry.Signed) + _entries.Take(count).Sum(entry => entry.Signed)
        : null;

    private static string DayBefore(string date) =>
        DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private StatementRefusedException NoStatement(string date, string reason) => new($"{Account}, the statement of {date}: {reason}");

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
        var (status, _, text, json) = await Exchange(request);
        using (json)
        {
            return json is null ? new Pulled(status, null, null, text)
                : status == HttpStatusCode.OK ? new Pulled(status, null, PageOf(json.RootElement), text)
                : new Pulled(status, Text(json.RootElement, "kind"), null, text);
        }
    }

    /// <summary>
    /// Sends a request and reads the response to its end: its status, its bytes, its text, and the text as JSON when it is that.
    /// With no response there is no status, and the text says why.
    /// </summary>
    private async Task<(HttpStatusCode? Status, byte[] Body, string Text, JsonDocument? Json)> Exchange(HttpRequestMessage request)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _secret);
        HttpResponseMessage response;
        try
        {
            response = await bank(request);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
        {
            return (null, [], error.Message, null);
        }

        using (response)
        {
            var body = await response.Content.ReadAsByteArrayAsync();
            var text = await response.Content.ReadAsStringAsync();
            try
            {
                return (response.StatusCode, body, text, JsonDocument.Parse(text));
            }
            catch (JsonException)
            {
                return (response.StatusCode, body, text, null);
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
