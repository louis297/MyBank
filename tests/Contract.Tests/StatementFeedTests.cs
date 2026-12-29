using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH3 R2 to R6 and R15 to R23: the statement feed as a client sees it, once for each backend, in the bank under test
/// that the tests share. Each test has accounts of its own, sets them up through the operator routes, and pulls with the
/// reference consumer. Every response passes through the check of CH1 R27 and CH3 R33, the version among it.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class StatementFeedTests(string backend)
{
    [Test]
    public async Task The_history_comes_page_by_page_with_none_left_out()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.Backend.NewAccount(oldEnough: true);
        var today = await bank.Backend.BusinessDate();
        var booked = new List<(string Direction, decimal Amount, DateOnly ValueDate)>();
        for (var n = 1; n <= 12; n++)
        {
            var (amount, valueDate) = (n * 10m + 0.25m, today.AddDays(-(n % 3)));
            var credit = n % 4 != 0;
            await (credit ? account.Credit(amount, valueDate) : account.Debit(amount, valueDate));
            booked.Add((credit ? "CRDT" : "DBIT", amount, valueDate));
        }

        // The whole history is there before the feed starts, so the first check that agrees serves all of it at once.
        await bank.StartFeed(account);
        await bank.Give(account, BankUnderTest.First);
        var consumer = bank.Consumer(account.Number);

        var pages = new List<ConsumerPage> { (await consumer.PullUntil(_ => consumer.Entries.Count > 0, limit: 5)).Page! };
        for (var n = 0; n < 3; n++)
        {
            pages.Add((await consumer.Pull(limit: 5)).Page!);
        }

        Assert.That(pages.Select(page => (page.Entries.Count, page.HasMore)), Is.EqualTo(new[] { (5, true), (5, true), (2, false), (0, false) }));
        Assert.That(
            consumer.Entries.Select(entry => (entry.Direction, ConsumerPage.Number(entry.Amount), DateOnly.Parse(entry.ValueDate))),
            Is.EqualTo(booked));
        Assert.That(consumer.Entries.Select(entry => (entry.BookingDate, entry.Kind, entry.Currency)).Distinct(), Is.EqualTo(new[] { ($"{today:yyyy-MM-dd}", "ordinary", "NZD") }));
        Assert.That(ConsumerPage.Number(pages[0].Balance), Is.EqualTo(pages[0].Entries.Sum(entry => entry.Signed)));
        Assert.That(ConsumerPage.Number(pages[2].Balance), Is.EqualTo(await account.Balance()));
        Assert.That((pages[3].Cursor, pages[3].Balance), Is.EqualTo((pages[2].Cursor, pages[2].Balance)));

        await consumer.AskAgainForAll();
    }

    [Test]
    public async Task More_arrives_after_an_empty_page()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();
        await account.Credit(10m);
        var consumer = await PulledToTheEnd(bank, account, entries: 1);
        var before = consumer.LastPage!;
        Assert.That(before.Entries, Is.Empty);

        await account.Credit(2.5m);
        var pulled = await consumer.PullUntil(_ => consumer.Entries.Count > 1);

        Assert.That(pulled.Page!.Entries.Select(entry => (entry.Direction, entry.Amount)), Is.EqualTo(new[] { ("CRDT", "2.50") }));
        Assert.That(string.CompareOrdinal(pulled.Page.CheckedDateTime, before.CheckedDateTime), Is.GreaterThanOrEqualTo(0));
        await consumer.AskAgainForAll();
    }

    [Test]
    public async Task An_undoing_is_a_new_last_entry_that_names_the_entry_it_undoes()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();
        await account.Credit(100m);
        await account.Debit(30m);
        var third = await account.Credit(50m);
        await account.Debit(20m);
        var consumer = await PulledToTheEnd(bank, account, entries: 4);

        await account.Undo(third);
        await consumer.PullUntil(_ => consumer.Entries.Count > 4);

        var undoing = consumer.Entries[4];
        Assert.That((undoing.Direction, undoing.Amount, undoing.Kind, undoing.ReturnOf, undoing.ReturnReason), Is.EqualTo(("DBIT", "50.00", "ordinary", consumer.Entries[2].EntryId, (string?)null)));
        Assert.That(consumer.Entries.Take(4).Select(entry => entry.ReturnOf), Is.All.Null);
        Assert.That(ConsumerPage.Number(consumer.LastPage!.Balance), Is.EqualTo(await account.Balance()));
        await consumer.AskAgainForAll();
    }

    [Test]
    public async Task A_movement_dated_in_the_past_is_a_new_last_entry()
    {
        var bank = await BankUnderTest.Shared(backend);
        var today = await bank.Backend.BusinessDate();
        var account = await bank.ServedAccount(oldEnough: true);
        await account.Credit(10m);
        var consumer = await PulledToTheEnd(bank, account, entries: 1);

        await account.Credit(1m, today.AddDays(-3));
        await consumer.PullUntil(_ => consumer.Entries.Count > 1);

        Assert.That((consumer.Entries[1].ValueDate, consumer.Entries[1].BookingDate), Is.EqualTo(($"{today.AddDays(-3):yyyy-MM-dd}", $"{today:yyyy-MM-dd}")));
    }

    /// <summary>It has a bank of its own: the business date may move on when a backend pays interest.</summary>
    [Test]
    public async Task Interest_and_tax_have_their_kinds()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var account = await bank.ServedAccount(paysInterest: true);
        await account.Credit(1000m);
        var paid = await account.PayInterest();

        var consumer = await PulledToTheEnd(bank, account, entries: 3);

        Assert.That(
            consumer.Entries.Select(entry => (entry.Direction, ConsumerPage.Number(entry.Amount), entry.Kind)),
            Is.EqualTo(new[] { ("CRDT", 1000m, "ordinary"), ("CRDT", paid.Interest, "interest"), ("DBIT", paid.Tax, "tax") }));
    }

    [Test]
    public async Task An_account_in_another_currency_has_a_feed_in_that_currency()
    {
        var bank = await BankUnderTest.Shared(backend);
        var nzd = await bank.ServedAccount();
        await nzd.Credit(10m);
        var ofNzd = await PulledToTheEnd(bank, nzd, entries: 1);
        var usd = await bank.ServedAccount("USD");
        await usd.Credit(7m);

        var ofUsd = await PulledToTheEnd(bank, usd, entries: 1);

        Assert.That((ofUsd.Entries[0].Currency, ofUsd.LastPage!.Currency, ofUsd.LastPage.Balance), Is.EqualTo(("USD", "USD", "7.00")));
        Assert.That((await ofNzd.Pull()).Page!.Entries, Is.Empty);
        Assert.That((ofNzd.LastPage!.Currency, ofNzd.LastPage.Balance), Is.EqualTo(("NZD", "10.00")));
        await ofNzd.AskAgainForAll();
    }

    [Test]
    public async Task A_new_feed_gives_an_empty_page_and_then_the_time_of_its_first_check()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();
        var consumer = bank.Consumer(account.Number);

        var pulled = await consumer.PullUntil(got => got.Page?.CheckedDateTime is not null);

        Assert.That(consumer.Entries, Is.Empty);
        Assert.That((pulled.Page!.HasMore, pulled.Page.Balance, pulled.Page.Currency), Is.EqualTo((false, "0.00", "NZD")));
    }

    [Test]
    public async Task An_account_that_the_caller_may_not_use_is_unknown_and_the_answer_does_not_say_why()
    {
        var bank = await BankUnderTest.Shared(backend);
        var ofSecond = await bank.ServedAccount(customer: BankUnderTest.Second);
        await ofSecond.Credit(3m);
        var givenToNobody = await bank.Backend.NewAccount();
        await bank.StartFeed(givenToNobody);

        var bodies = new List<string>();
        foreach (var number in new[] { "99-0001-9999999-000", givenToNobody.Number, ofSecond.Number })
        {
            var (status, body) = await Get(bank, $"/v1/accounts/{number}/entries");
            Assert.That((status, body["kind"]!.GetValue<string>()), Is.EqualTo((HttpStatusCode.NotFound, "unknownAccount")));
            body.Remove("traceId");
            bodies.Add(body.ToJsonString());
        }

        Assert.That(bodies.Distinct().Count(), Is.EqualTo(1), string.Join("\n", bodies));

        var second = bank.Consumer(ofSecond.Number, BankUnderTest.Second);
        await second.PullUntil(_ => second.Entries.Count == 1);
    }

    [Test]
    public async Task A_request_outside_its_form_is_invalid()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();
        var feed = $"/v1/accounts/{account.Number}/entries";
        string[] requests =
        [
            $"{feed}?page=2",
            $"{feed}?limit=0",
            $"{feed}?limit=1&limit=2",
            $"{feed}?cursor=",
            $"{feed}?cursor={new string('a', 201)}",
            "/v1/accounts/9900010000002000/entries",
        ];

        foreach (var request in requests)
        {
            var (status, body) = await Get(bank, request);
            Assert.That((status, body["kind"]!.GetValue<string>()), Is.EqualTo((HttpStatusCode.BadRequest, "invalidRequest")), request);
            Assert.That(body["detail"], Is.Not.Null, request);
        }
    }

    [Test]
    public async Task A_cursor_that_is_not_of_the_feed_is_unknown_and_the_consumers_own_goes_on()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();
        await account.Credit(10m);
        var consumer = await PulledToTheEnd(bank, account, entries: 1);
        var other = await bank.ServedAccount();
        await other.Credit(20m);
        var cursor = consumer.Cursor!;
        string[] cursors =
        [
            (await PulledToTheEnd(bank, other, entries: 1)).Cursor!,
            new string('a', 60),
            cursor[..^1] + (cursor[^1] == 'A' ? 'B' : 'A'),
        ];

        foreach (var unknown in cursors)
        {
            var (status, body) = await Get(bank, $"/v1/accounts/{account.Number}/entries?cursor={unknown}");
            Assert.That((status, body["kind"]!.GetValue<string>()), Is.EqualTo((HttpStatusCode.BadRequest, "unknownCursor")), unknown);
            Assert.That((await consumer.Pull()).Page!.Entries, Is.Empty);
        }
    }

    [Test]
    public async Task A_stopped_feed_says_so_at_its_end_and_gives_the_entries_before_it()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();
        await account.Credit(100m);
        await account.Debit(30m);
        await account.Credit(50m);
        var consumer = await PulledToTheEnd(bank, account, entries: 3);
        var other = await bank.ServedAccount();
        await other.Credit(5m);

        await account.DifferBy(0.01m);
        await account.Debit(20m);
        var stopped = await consumer.PullUntil(got => got.Kind == "feedStopped");

        Assert.That(stopped.Status, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(consumer.Entries, Has.Count.EqualTo(3), "no entry came before the feed stopped");
        for (var n = 0; n < 3; n++)
        {
            Assert.That((await consumer.Pull()).Kind, Is.EqualTo("feedStopped"), "never an empty page");
        }

        // The page from the start may have been of fewer entries when it first came. Now it has the three.
        var fromTheStart = (await consumer.AskAgainFromTheStart()).Page!;
        Assert.That((fromTheStart.Entries.Count, fromTheStart.HasMore), Is.EqualTo((3, false)));
        await PulledToTheEnd(bank, other, entries: 1);
        await BankUnderTest.WaitForHealth(bank.Api, "channels:feeds", "degraded");

        await account.PutRight();
        await consumer.PullUntil(_ => consumer.Entries.Count == 4);
        Assert.That((consumer.Entries[3].Direction, consumer.Entries[3].Amount, consumer.LastPage!.Balance), Is.EqualTo(("DBIT", "20.00", "100.00")));
    }

    [Test]
    public async Task A_method_that_the_route_does_not_have_answers_405()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/accounts/{account.Number}/entries");

        using var response = await bank.Send(BankUnderTest.First, request, operation: null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
        Assert.That(response.Content.Headers.Allow, Is.EqualTo(new[] { "GET" }));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("kind").GetString(), Is.EqualTo("unknownRoute"));
    }

    // ---- CH11 R12 to R14: a path and a method as they are written ----

    [Test]
    public async Task An_account_number_that_is_encoded_once_is_the_account_and_one_that_is_encoded_twice_is_none()
    {
        var (bank, account) = await WithAnEntry();
        Assert.That(account.Number, Does.Contain("9"));

        var plain = await AsWritten(bank, "GET", $"/v1/accounts/{account.Number}/entries");
        var once = await AsWritten(bank, "GET", $"/v1/accounts/{account.Number.Replace("9", "%39")}/entries");
        var twice = await AsWritten(bank, "GET", $"/v1/accounts/{account.Number.Replace("9", "%2539")}/entries");

        Assert.That((plain.Status, once.Status), Is.EqualTo((HttpStatusCode.OK, HttpStatusCode.OK)));
        Assert.That(plain.Body["entries"]!.AsArray(), Has.Count.EqualTo(1));
        foreach (var page in new[] { plain.Body, once.Body })
        {
            // Intake checks the balance again and again.
            page.Remove("checkedDateTime");
        }

        Assert.That(once.Body.ToJsonString(), Is.EqualTo(plain.Body.ToJsonString()));
        Assert.That((twice.Status, twice.Kind), Is.EqualTo((HttpStatusCode.BadRequest, "invalidRequest")));
    }

    [TestCase("/v1/accounts/{0}/entries/")]
    [TestCase("/v1//accounts/{0}/entries")]
    public async Task A_path_with_an_empty_segment_is_no_route(string path)
    {
        var (bank, account) = await WithAnEntry();

        var got = await AsWritten(bank, "GET", string.Format(System.Globalization.CultureInfo.InvariantCulture, path, account.Number));

        Assert.That((got.Status, got.Kind), Is.EqualTo((HttpStatusCode.NotFound, "unknownRoute")));
    }

    [Test]
    public async Task A_method_in_small_letters_is_none_that_the_route_has()
    {
        var (bank, account) = await WithAnEntry();

        var got = await AsWritten(bank, "get", $"/v1/accounts/{account.Number}/entries");

        Assert.That((got.Status, got.Kind, got.Allow), Is.EqualTo((HttpStatusCode.MethodNotAllowed, "unknownRoute", "GET")));
    }

    /// <summary>A served account whose one entry a reference consumer has pulled.</summary>
    private async Task<(BankUnderTest Bank, ITestAccount Account)> WithAnEntry()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();
        await account.Credit(10m);
        await PulledToTheEnd(bank, account, entries: 1);
        return (bank, account);
    }

    private static async Task<(HttpStatusCode Status, string? Kind, string Allow, JsonObject Body)> AsWritten(BankUnderTest bank, string method, string path)
    {
        using var response = await bank.SendAsWritten(BankUnderTest.First, method, path, BankUnderTest.ListEntries);
        var body = (JsonObject)JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        return (response.StatusCode, body["kind"]?.GetValue<string>(), string.Join(", ", response.Content.Headers.Allow), body);
    }

    /// <summary>A reference consumer that has pulled every entry of the account, and then an empty page.</summary>
    internal static async Task<ReferenceConsumer> PulledToTheEnd(BankUnderTest bank, ITestAccount account, int entries)
    {
        var consumer = bank.Consumer(account.Number);
        await consumer.PullUntil(_ => consumer.Entries.Count >= entries);
        Assert.That(consumer.Entries, Has.Count.EqualTo(entries));
        Assert.That((await consumer.Pull()).Page!.Entries, Is.Empty);
        return consumer;
    }

    private static async Task<(HttpStatusCode Status, JsonObject Body)> Get(BankUnderTest bank, string uri, string credential = BankUnderTest.First)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await bank.Send(credential, request, BankUnderTest.ListEntries);
        return (response.StatusCode, (JsonObject)JsonNode.Parse(await response.Content.ReadAsStringAsync())!);
    }
}
