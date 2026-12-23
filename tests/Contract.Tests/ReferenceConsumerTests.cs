using System.Net;
using System.Text;

namespace MyBank.Contract.Tests;

/// <summary>CH3, Test list, R34: the reference consumer, against made-up banks.</summary>
public sealed class ReferenceConsumerTests
{
    private const string Account = "99-0001-0000002-000";

    [Test]
    public async Task It_sends_no_cursor_at_first_and_then_the_cursor_it_was_given()
    {
        var bank = new MadeUpBank(Page("a.~_-Z", "10.00", Credit("e1", "10.00")), Page("second", "10.00"), Page("second", "10.00"));
        var consumer = bank.Consumer();

        await consumer.Pull();
        await consumer.Pull(limit: 5);
        await consumer.Pull();

        Assert.That(bank.Asked, Is.EqualTo(new[]
        {
            $"GET /v1/accounts/{Account}/entries",
            $"GET /v1/accounts/{Account}/entries?cursor=a.~_-Z&limit=5",
            $"GET /v1/accounts/{Account}/entries?cursor=second",
        }));
    }

    [Test]
    public async Task After_a_page_it_holds_the_entries_and_the_new_cursor()
    {
        var bank = new MadeUpBank(Page("one", "10.00", Credit("e1", "10.00")), Page("two", "7.50", Debit("e2", "2.50")));
        var consumer = bank.Consumer();
        Assert.That((consumer.Cursor, consumer.Entries.Count, consumer.LastPage), Is.EqualTo(((string?)null, 0, (ConsumerPage?)null)));

        var first = await consumer.Pull();
        await consumer.Pull();

        Assert.That(first.Page!.Entries.Select(entry => entry.EntryId), Is.EqualTo(new[] { "e1" }));
        Assert.That(consumer.Entries.Select(entry => (entry.EntryId, entry.Direction, entry.Amount)), Is.EqualTo(new[] { ("e1", "CRDT", "10.00"), ("e2", "DBIT", "2.50") }));
        Assert.That(consumer.Cursor, Is.EqualTo("two"));
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("7.50"));
    }

    [Test]
    public async Task After_an_error_or_a_failure_it_holds_what_it_held()
    {
        var bank = new MadeUpBank(
            Page("one", "10.00", Credit("e1", "10.00")),
            Answer(HttpStatusCode.ServiceUnavailable, """{ "status": 503, "kind": "feedStopped", "title": "Stopped.", "traceId": "t" }"""),
            Answer(HttpStatusCode.BadGateway, ""),
            Answer(HttpStatusCode.OK, ""),
            () => throw new HttpRequestException("no connection"));
        var consumer = bank.Consumer();
        await consumer.Pull();

        var got = new List<(HttpStatusCode?, string?, ConsumerPage?)>();
        for (var n = 0; n < 4; n++)
        {
            var pulled = await consumer.Pull();
            got.Add((pulled.Status, pulled.Kind, pulled.Page));
            Assert.That((consumer.Cursor, consumer.Entries.Count, consumer.LastPage!.Balance), Is.EqualTo(("one", 1, "10.00")));
        }

        Assert.That(got, Is.EqualTo(new (HttpStatusCode?, string?, ConsumerPage?)[]
        {
            (HttpStatusCode.ServiceUnavailable, "feedStopped", null),
            (HttpStatusCode.BadGateway, null, null),
            (HttpStatusCode.OK, null, null),
            (null, null, null),
        }));
        Assert.That(bank.Asked.Skip(1).Distinct(), Is.EqualTo(new[] { $"GET /v1/accounts/{Account}/entries?cursor=one" }));
    }

    [Test]
    public async Task Given_another_secret_it_presents_that_one_and_goes_on_from_the_cursor_it_has()
    {
        var bank = new MadeUpBank(Page("one", "10.00", Credit("e1", "10.00")), Page("two", "11.00", Credit("e2", "1.00")));
        var consumer = bank.Consumer();
        await consumer.Pull();

        consumer.GiveSecret("the-second-secret");
        await consumer.Pull();

        Assert.That(bank.Presented, Is.EqualTo(new[] { "Bearer the-first-secret", "Bearer the-second-secret" }));
        Assert.That(bank.Asked[1], Is.EqualTo($"GET /v1/accounts/{Account}/entries?cursor=one"));
        Assert.That(consumer.Entries.Select(entry => entry.EntryId), Is.EqualTo(new[] { "e1", "e2" }));
    }

    [Test]
    public async Task Under_another_secret_it_refuses_an_entry_id_that_it_holds_from_before()
    {
        var bank = new MadeUpBank(Page("one", "10.00", Credit("e1", "10.00")), Page("two", "11.00", Credit("e1", "1.00")));
        var consumer = bank.Consumer();
        await consumer.Pull();
        consumer.GiveSecret("the-second-secret");

        Assert.That(async () => await consumer.Pull(), Throws.TypeOf<PageRefusedException>().With.Message.Contains("e1"));
    }

    private static IEnumerable<TestCaseData> Refused()
    {
        yield return Case("An entry id that it holds", "e1", Page("two", "11.00", Credit("e1", "1.00")));
        yield return Case("An entry id twice in one page", "e2", Page("two", "12.00", Credit("e2", "1.00"), Credit("e2", "1.00")));
        yield return Case("A balance that is off by one cent", "11.01", Page("two", "11.01", Credit("e2", "1.00")));
        yield return Case("A balance that moves with no entry", "10.01", Page("one", "10.01"));
        yield return Case("An entry in USD in a feed in NZD", "USD", Page("two", "11.00", Credit("e2", "1.00", currency: "USD")));
        yield return Case("A balance in USD in a feed in NZD", "USD", PageIn("USD", "two", "11.00", Credit("e2", "1.00")));
        yield return Case("A return of an entry that it does not hold", "e9", Page("two", "9.00", Debit("e2", "1.00", returnOf: "e9")));
        yield return Case("A return of an entry of the same direction", "e1", Page("two", "20.00", Credit("e2", "10.00", returnOf: "e1")));
        yield return Case("A return of an entry that comes after it", "e3", Page("two", "10.00", Debit("e2", "1.00", returnOf: "e3"), Credit("e3", "1.00")));

        static TestCaseData Case(string name, string word, Func<HttpResponseMessage> second) => new TestCaseData(word, second).SetName(name);
    }

    [TestCaseSource(nameof(Refused))]
    public async Task A_second_page_is_refused_and_nothing_of_it_is_held(string word, Func<HttpResponseMessage> second)
    {
        var bank = new MadeUpBank(Page("one", "10.00", Credit("e1", "10.00")), second);
        var consumer = bank.Consumer();
        await consumer.Pull();

        Assert.That(() => consumer.Pull(), Throws.TypeOf<PageRefusedException>().With.Message.Contains(word).And.Message.Contains(Account));
        Assert.That((consumer.Cursor, consumer.Entries.Count), Is.EqualTo(("one", 1)));
    }

    [Test]
    public async Task An_entry_id_that_another_consumer_of_the_run_holds_is_refused()
    {
        var ids = new RunIds();
        await new MadeUpBank(Page("one", "10.00", Credit("e1", "10.00"))).Consumer(ids, "99-0001-0000003-000").Pull();
        var consumer = new MadeUpBank(Page("one", "10.00", Credit("e1", "10.00"))).Consumer(ids);

        Assert.That(() => consumer.Pull(), Throws.TypeOf<PageRefusedException>().With.Message.Contains("99-0001-0000003-000"));
    }

    [Test]
    public async Task It_takes_a_field_and_a_kind_that_it_does_not_know_and_a_return_of_an_entry_it_holds()
    {
        var bank = new MadeUpBank(
            Page("one", "10.00", Credit("e1", "10.00").Replace("\"ordinary\"", "\"fee\", \"note\": { \"any\": [1, null] }", StringComparison.Ordinal)),
            Page("two", "0.00", Debit("e2", "10.00", returnOf: "e1")));
        var consumer = bank.Consumer();

        await consumer.Pull();
        await consumer.Pull();

        Assert.That(consumer.Entries.Select(entry => (entry.Kind, entry.Counterparty, entry.ReturnOf)), Is.EqualTo(
            new[] { ("fee", (ConsumerCounterparty?)null, (string?)null), ("ordinary", null, "e1") }));
    }

    [Test]
    public async Task Asked_again_the_same_entries_pass_and_so_do_more_after_them()
    {
        var bank = new MadeUpBank([
            .. TwoPagesAndAnEmptyOne(),
            Page("one", "8.00", Credit("e1", "10.00"), Debit("e2", "2.00")),
            Page("two", "9.00", Credit("e3", "1.00")),
            Page("three", "19.00", Credit("e4", "10.00")),
        ]);
        var consumer = await bank.ConsumerAfter(3);

        var pages = await consumer.AskAgainForAll();

        Assert.That(pages.Select(page => page.Entries.Count), Is.EqualTo(new[] { 2, 1, 1 }));
        Assert.That(bank.Asked.Skip(3), Is.EqualTo(new[]
        {
            $"GET /v1/accounts/{Account}/entries?limit=2",
            $"GET /v1/accounts/{Account}/entries?cursor=one&limit=2",
            $"GET /v1/accounts/{Account}/entries?cursor=two&limit=2",
        }));
        Assert.That((consumer.Cursor, consumer.Entries.Count), Is.EqualTo(("two", 3)), "it stores nothing of what it asks again");
    }

    private static IEnumerable<TestCaseData> OtherAnswers()
    {
        yield return Case("Another order", Page("one", "8.00", Debit("e2", "2.00"), Credit("e1", "10.00")));
        yield return Case("Another amount", Page("one", "8.00", Credit("e1", "10.01"), Debit("e2", "2.00")));
        yield return Case("Another value date", Page("one", "8.00", Credit("e1", "10.00").Replace("2026-12-02", "2026-12-03", StringComparison.Ordinal), Debit("e2", "2.00")));
        yield return Case("A return of that was not there", Page("one", "8.00", Credit("e1", "10.00"), Debit("e2", "2.00", returnOf: "e1")));
        yield return Case("The first left out", Page("one", "-2.00", Debit("e2", "2.00")));
        yield return Case("The last left out", Page("one", "10.00", Credit("e1", "10.00")));
        yield return Case("None at all", Page("one", "0.00"));
        yield return Case("Another balance", Page("one", "8.01", Credit("e1", "10.00"), Debit("e2", "2.00")));
        yield return Case("An error", Answer(HttpStatusCode.BadRequest, """{ "status": 400, "kind": "unknownCursor", "title": "Unknown.", "traceId": "t" }"""));

        static TestCaseData Case(string name, Func<HttpResponseMessage> answer) => new TestCaseData(answer).SetName($"Asked again: {name}");
    }

    [TestCaseSource(nameof(OtherAnswers))]
    public async Task Asked_again_another_answer_is_refused(Func<HttpResponseMessage> answer)
    {
        var bank = new MadeUpBank([.. TwoPagesAndAnEmptyOne(), answer]);
        var consumer = await bank.ConsumerAfter(3);

        Assert.That(() => consumer.AskAgainForAll(), Throws.TypeOf<PageRefusedException>());
    }

    [Test]
    public async Task Asked_again_from_the_start_an_error_is_given_back()
    {
        var bank = new MadeUpBank([
            .. TwoPagesAndAnEmptyOne(),
            Page("one", "8.00", Credit("e1", "10.00"), Debit("e2", "2.00")),
            Answer(HttpStatusCode.ServiceUnavailable, """{ "status": 503, "kind": "feedStopped", "title": "Stopped.", "traceId": "t" }"""),
        ]);
        var consumer = await bank.ConsumerAfter(3);

        Assert.That((await consumer.AskAgainFromTheStart()).Page!.Entries, Has.Count.EqualTo(2));
        Assert.That((await consumer.AskAgainFromTheStart()).Kind, Is.EqualTo("feedStopped"));
    }

    private static Func<HttpResponseMessage>[] TwoPagesAndAnEmptyOne() =>
    [
        Page("one", "8.00", Credit("e1", "10.00"), Debit("e2", "2.00")),
        Page("two", "9.00", Credit("e3", "1.00")),
        Page("two", "9.00"),
    ];

    private static string Credit(string id, string amount, string currency = "NZD", string? returnOf = null) => Entry(id, "CRDT", amount, currency, returnOf);

    private static string Debit(string id, string amount, string currency = "NZD", string? returnOf = null) => Entry(id, "DBIT", amount, currency, returnOf);

    private static string Entry(string id, string direction, string amount, string currency, string? returnOf) =>
        $$"""
        { "entryId": "{{id}}", "direction": "{{direction}}", "amount": { "amount": "{{amount}}", "currency": "{{currency}}" },
          "bookingDate": "2026-12-05", "valueDate": "2026-12-02", "kind": "ordinary"{{(returnOf is null ? "" : $", \"returnOf\": \"{returnOf}\"")}} }
        """;

    private static Func<HttpResponseMessage> Page(string cursor, string balance, params string[] entries) => PageIn("NZD", cursor, balance, entries);

    private static Func<HttpResponseMessage> PageIn(string currency, string cursor, string balance, params string[] entries) => Answer(
        HttpStatusCode.OK,
        $$"""
        { "entries": [ {{string.Join(", ", entries)}} ], "cursor": "{{cursor}}", "hasMore": false,
          "statementBalance": { "amount": "{{balance}}", "currency": "{{currency}}" } }
        """);

    private static Func<HttpResponseMessage> Answer(HttpStatusCode status, string body) =>
        () => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>A bank that gives the answers of the test, one after the other, whatever it is asked, and keeps what it was asked.</summary>
    private sealed class MadeUpBank(params Func<HttpResponseMessage>[] answers)
    {
        private int _next;

        public List<string> Asked { get; } = [];

        /// <summary>What each request presented.</summary>
        public List<string?> Presented { get; } = [];

        public ReferenceConsumer Consumer(RunIds? ids = null, string account = Account) => new(Answer, account, "the-first-secret", ids ?? new RunIds());

        /// <summary>A consumer that has pulled so many times, with a limit of 2.</summary>
        public async Task<ReferenceConsumer> ConsumerAfter(int pulls)
        {
            var consumer = Consumer();
            for (var n = 0; n < pulls; n++)
            {
                await consumer.Pull(limit: 2);
            }

            return consumer;
        }

        private Task<HttpResponseMessage> Answer(HttpRequestMessage request)
        {
            Asked.Add($"{request.Method} {request.RequestUri!.OriginalString}");
            Presented.Add(request.Headers.Authorization?.ToString());
            return Task.FromResult(answers[_next++]());
        }
    }
}
