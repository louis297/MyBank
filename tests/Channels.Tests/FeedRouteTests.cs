using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Feeds;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH3 R4, R5, R16, R17 and R25, CH4 R46, CH5 R32 and CH6 R34: the feed route in the frame, with a test database behind it.</summary>
public class FeedRouteTests
{
    [Test]
    public async Task A_page_is_written_as_the_contract_has_it()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.Empty(database.Channels);
        feed.Time.Advance(TimeSpan.FromMilliseconds(900));
        feed.Canned.Credit("1", 100m, valued: BusinessDate.Of(2026, 12, 2)).Debit("2", 30.5m);
        await feed.Run();
        var stored = await feed.Stored();
        await using var program = await Program(database.Channels, feed.Caller);

        var body = await Page(program, feed.Account);

        Assert.That(body, Is.EqualTo(
            $$"""
            {"entries":[
            {"entryId":"{{stored[0].EntryId}}","direction":"CRDT","amount":{"amount":"100.00","currency":"NZD"},"bookingDate":"2026-12-05","valueDate":"2026-12-02","kind":"ordinary"},
            {"entryId":"{{stored[1].EntryId}}","direction":"DBIT","amount":{"amount":"30.50","currency":"NZD"},"bookingDate":"2026-12-05","valueDate":"2026-12-05","kind":"ordinary"}
            ],"cursor":"{{await feed.CursorAfter(2)}}","hasMore":false,"statementBalance":{"amount":"69.50","currency":"NZD"},"checkedDateTime":"2026-12-22T09:30:00Z"}
            """.ReplaceLineEndings("")));
    }

    [Test]
    public async Task An_interest_a_tax_and_an_undoing_are_written_with_their_kind_and_the_undoing_with_its_return_of()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.Empty(database.Channels);
        feed.Canned.Credit("1", 5m, MovementKind.Interest).Debit("2", 1m, MovementKind.Tax).Undo("3", "1");
        await feed.Run();
        await using var program = await Program(database.Channels, feed.Caller);

        using var json = JsonDocument.Parse(await Page(program, feed.Account));

        var entries = json.RootElement.GetProperty("entries").EnumerateArray().ToList();
        Assert.That(entries.Select(entry => entry.GetProperty("kind").GetString()), Is.EqualTo(new[] { "interest", "tax", "interest" }));
        Assert.That(entries[2].GetProperty("returnOf").GetString(), Is.EqualTo(entries[0].GetProperty("entryId").GetString()));
        Assert.That(entries[2].GetProperty("direction").GetString(), Is.EqualTo("DBIT"));
        Assert.That(entries[2].GetProperty("amount").GetProperty("amount").GetString(), Is.EqualTo("5.00"));
        Assert.That(entries.SelectMany(entry => entry.EnumerateObject()).Select(field => field.Name).Distinct(), Is.EquivalentTo(
            new[] { "entryId", "direction", "amount", "bookingDate", "valueDate", "kind", "returnOf" }));
        Assert.That(entries.Take(2).Any(entry => entry.TryGetProperty("returnOf", out _)), Is.False);
    }

    [Test]
    public async Task An_entry_says_what_is_known_of_the_payment_behind_it_and_leaves_out_what_is_not()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.Empty(database.Channels);
        using var payments = new PaymentsOfTest(database.Payments);
        feed.Bookings = payments.Known;
        var (with, without) = (await payments.Booked(feed.Account, "pay-1"), await payments.Booked(feed.Account, "pay-2", reference: null));
        feed.Canned.Add(feed.Canned.MovementOf("1", Direction.Debit, 600m, booking: with)).Add(feed.Canned.MovementOf("2", Direction.Debit, 600m, booking: without)).Undo("3", "1");
        await feed.Run();
        await using var program = await Program(database.Channels, feed.Caller);

        var body = await Page(program, feed.Account);

        using var json = JsonDocument.Parse(body);
        var entries = json.RootElement.GetProperty("entries").EnumerateArray().Select(entry => entry.EnumerateObject().ToDictionary(field => field.Name, field => field.Value.GetRawText())).ToList();
        const string payee = """{"name":"Harbour Supplies Ltd","account":"06-0501-0987654-001"}""";
        Assert.That(
            entries.Select(entry => (entry.GetValueOrDefault("endToEndId"), entry.GetValueOrDefault("counterparty"), entry.GetValueOrDefault("reference"))),
            Is.EqualTo(new (string?, string?, string?)[] { ("\"pay-1\"", payee, "\"Order 88\""), ("\"pay-2\"", payee, null), (null, null, null) }));
        Assert.That(entries.SelectMany(entry => entry.Keys).Distinct(), Is.EquivalentTo(
            new[] { "entryId", "direction", "amount", "bookingDate", "valueDate", "kind", "returnOf", "endToEndId", "counterparty", "reference" }));
        Assert.That(body, Does.Not.Contain("null").And.Not.Contain("MB-"));
    }

    [Test]
    public async Task Money_that_arrives_is_written_with_its_payer_and_a_payment_that_came_back_with_what_it_returns_and_why()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.Empty(database.Channels);
        using var payments = new PaymentsOfTest(database.Payments);
        feed.Bookings = payments.Known;
        var debit = await payments.Booked(feed.Account);
        feed.Canned.Add(feed.Canned.MovementOf("1", Direction.Credit, 250m, booking: await payments.Inward(feed.Account)))
            .Add(feed.Canned.MovementOf("2", Direction.Debit, 600m, booking: debit))
            .Add(feed.Canned.MovementOf("3", Direction.Credit, 600m, booking: await payments.ComesBack(debit)))
            .Undo("4", "2");
        await feed.Run();
        var ids = (await feed.Stored()).Select(entry => entry.EntryId).ToList();
        await using var program = await Program(database.Channels, feed.Caller);

        var body = await Page(program, feed.Account);

        Assert.That(Written(body), Is.EqualTo(new[]
        {
            "direction=CRDT counterparty=(Aroha Ngāta, 12-3456-0123456-000) reference=INV 20417",
            "direction=DBIT endToEndId=pay-1 counterparty=(Harbour Supplies Ltd, 06-0501-0987654-001) reference=Order 88",
            $"direction=CRDT endToEndId=pay-1 counterparty=(Harbour Supplies Ltd, 06-0501-0987654-001) reference=Order 88 returnOf={ids[1]} returnReason=AC04",
            $"direction=CRDT returnOf={ids[1]}",
        }));
        Assert.That(body, Does.Not.Contain("null").And.Not.Contain("MB-"));
    }

    [Test]
    public async Task An_inward_payment_that_went_back_is_written_with_its_payer_what_it_returns_and_why()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.Empty(database.Channels);
        using var payments = new PaymentsOfTest(database.Payments);
        feed.Bookings = payments.Known;
        var (first, second) = (await payments.Inward(feed.Account), await payments.Inward(feed.Account, reference: null));
        feed.Canned.Add(feed.Canned.MovementOf("1", Direction.Credit, 250m, booking: first))
            .Add(feed.Canned.MovementOf("2", Direction.Credit, 250m, booking: second))
            .Add(feed.Canned.MovementOf("3", Direction.Debit, 250m, booking: await payments.SentBack(feed.Account, first)))
            .Add(feed.Canned.MovementOf("4", Direction.Debit, 250m, booking: await payments.Recalled(second)));
        await feed.Run();
        var ids = (await feed.Stored()).Select(entry => entry.EntryId).ToList();
        await using var program = await Program(database.Channels, feed.Caller);

        var body = await Page(program, feed.Account);

        Assert.That(Written(body), Is.EqualTo(new[]
        {
            "direction=CRDT counterparty=(Aroha Ngāta, 12-3456-0123456-000) reference=INV 20417",
            "direction=CRDT counterparty=(Aroha Ngāta, 12-3456-0123456-000)",
            $"direction=DBIT endToEndId=ret-1 counterparty=(Aroha Ngāta, 12-3456-0123456-000) reference=INV 20417 returnOf={ids[0]} returnReason=MS02",
            $"direction=DBIT counterparty=(Aroha Ngāta, 12-3456-0123456-000) returnOf={ids[1]} returnReason=FOCR",
        }));
        Assert.That(body, Does.Not.Contain("null").And.Not.Contain("MB-"));
    }

    /// <summary>Each entry of a page as its fields, in their order, but those that every entry has.</summary>
    private static IReadOnlyList<string> Written(string body)
    {
        using var json = JsonDocument.Parse(body);
        return
        [
            .. json.RootElement.GetProperty("entries").EnumerateArray()
                .Select(entry => string.Join(' ', entry.EnumerateObject().Where(field => field.Name is not ("entryId" or "amount" or "bookingDate" or "valueDate" or "kind")).Select(field => $"{field.Name}={Text(field.Value)}"))),
        ];

        static string Text(JsonElement value) => value.ValueKind == JsonValueKind.Object
            ? $"({string.Join(", ", value.EnumerateObject().Select(member => member.Value.GetString()))})"
            : value.GetString()!;
    }

    [Test]
    public async Task A_feed_with_no_check_that_agreed_has_no_time_and_an_amount_has_the_places_of_its_currency()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.Empty(database.Channels, "JPY");
        await using var program = await Program(database.Channels, feed.Caller);

        Assert.That(await Page(program, feed.Account), Is.EqualTo(
            $$$"""{"entries":[],"cursor":"{{{Cursor.Write(Place.Start(feed.FeedId))}}}","hasMore":false,"statementBalance":{"amount":"0","currency":"JPY"}}"""));

        feed.Canned.Debit("1", 1050m);
        await feed.Run();
        using var json = JsonDocument.Parse(await Page(program, feed.Account));
        Assert.That(json.RootElement.GetProperty("entries")[0].GetProperty("amount").GetProperty("amount").GetString(), Is.EqualTo("1050"));
        Assert.That(json.RootElement.GetProperty("statementBalance").GetProperty("amount").GetString(), Is.EqualTo("-1050"));
    }

    [Test]
    public async Task A_balance_below_zero_has_a_minus_sign()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.Empty(database.Channels);
        feed.Canned.Debit("1", 10m);
        await feed.Run();
        await using var program = await Program(database.Channels, feed.Caller);

        Assert.That(await Page(program, feed.Account), Does.Contain("""  "statementBalance":{"amount":"-10.00","currency":"NZD"}  """.Trim()));
    }

    [Test]
    public async Task The_cursor_and_the_limit_of_the_query_are_used()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.OfFive(database.Channels);
        await using var program = await Program(database.Channels, feed.Caller);

        using var json = JsonDocument.Parse(await Page(program, feed.Account, $"?limit=2&cursor={await feed.CursorAfter(2)}"));

        Assert.That(json.RootElement.GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("amount").GetProperty("amount").GetString()), Is.EqualTo(new[] { "50.00", "20.00" }));
        Assert.That(json.RootElement.GetProperty("hasMore").GetBoolean(), Is.True);
    }

    [Test]
    public async Task The_four_cases_of_an_unknown_account_look_the_same()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.OfFive(database.Channels);
        var other = await MadeCustomer(database.Channels);
        var (givenToNobody, _) = await StartedFeed(database.Channels);
        await using var caller = await Program(database.Channels, feed.Caller);
        await using var another = await Program(database.Channels, other);
        await using var nobody = await Program(database.Channels, "Nobody");

        var bodies = new List<string>();
        foreach (var (program, account) in new[] { (nobody, feed.Account), (another, feed.Account), (caller, Account()), (caller, givenToNobody) })
        {
            using var response = await program.Client.GetAsync(Path(account));
            var body = await Responses.IsError(response, HttpStatusCode.NotFound, "unknownAccount");
            Assert.That(body.TryGetProperty("detail", out _), Is.False);
            bodies.Add(body.GetRawText().Replace(body.GetProperty("traceId").GetString()!, "", StringComparison.Ordinal));
        }

        Assert.That(bodies.Distinct().Count(), Is.EqualTo(1), string.Join("\n", bodies));
    }

    [Test]
    public async Task A_cursor_the_bank_did_not_give_answers_400_unknown_cursor_with_no_detail()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.OfFive(database.Channels);
        await using var program = await Program(database.Channels, feed.Caller);

        foreach (var cursor in new[] { "abc", new string('a', 200), "~._-" })
        {
            using var response = await program.Client.GetAsync($"{Path(feed.Account)}?cursor={cursor}");
            var body = await Responses.IsError(response, HttpStatusCode.BadRequest, "unknownCursor");
            Assert.That(body.TryGetProperty("detail", out _), Is.False);
        }
    }

    [TestCase("9900010000002000", "", "accountNumber")]
    [TestCase("99-0001-0000002-000%0A", "", "accountNumber")]
    [TestCase(null, "?limit=0", "limit")]
    [TestCase(null, "?limit=101", "limit")]
    [TestCase(null, "?limit=-1", "limit")]
    [TestCase(null, "?limit=%2B5", "limit")]
    [TestCase(null, "?limit=05", "limit")]
    [TestCase(null, "?limit=1.0", "limit")]
    [TestCase(null, "?limit=ten", "limit")]
    [TestCase(null, "?limit=", "limit")]
    [TestCase(null, "?limit=99999999999999999999", "limit")]
    [TestCase(null, "?limit=%D9%A5", "limit")]
    [TestCase(null, "?cursor=", "cursor")]
    [TestCase(null, "?cursor=a%20b", "cursor")]
    [TestCase(null, "?cursor=a%2Fb", "cursor")]
    [TestCase(null, "?page=2", "page")]
    public async Task A_value_outside_its_form_answers_400_before_anything_is_read(string? account, string query, string named)
    {
        // The store is on a server that does not exist: a read would be a fault.
        var nowhere = new SqlConnectionStringBuilder { DataSource = "nowhere.invalid", UserID = "u", Password = "p", ConnectTimeout = 1 }.ConnectionString;
        await using var program = await Program(nowhere, "nobody");

        using var response = await program.Client.GetAsync(Path(account ?? "99-0001-0000002-000") + query);

        var body = await Responses.IsError(response, HttpStatusCode.BadRequest, "invalidRequest");
        Assert.That(body.GetProperty("detail").GetString(), Does.Contain($"'{named}'"));
    }

    [Test]
    public async Task A_cursor_of_201_characters_answers_400_invalid_request()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await Program(database.Channels, "nobody");

        using var response = await program.Client.GetAsync($"{Path(Account())}?cursor={new string('a', 201)}");

        var body = await Responses.IsError(response, HttpStatusCode.BadRequest, "invalidRequest");
        Assert.That(body.GetProperty("detail").GetString(), Does.Contain("'cursor'"));
    }

    [TestCase(1)]
    [TestCase(100)]
    public async Task A_limit_at_an_edge_is_taken(int limit)
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.OfFive(database.Channels);
        await using var program = await Program(database.Channels, feed.Caller);

        using var json = JsonDocument.Parse(await Page(program, feed.Account, $"?limit={limit}"));

        Assert.That(json.RootElement.GetProperty("entries").GetArrayLength(), Is.EqualTo(Math.Min(limit, 5)));
    }

    /// <summary>A program that serves the feed route from the store, with one credential of the name.</summary>
    internal static Task<FrameProgram> Program(string channels, string credential)
    {
        var configuration = FrameProgram.Credentials((credential, FrameProgram.Secret));
        configuration["ConnectionStrings:Channels"] = channels;
        return FrameProgram.Start(_ => [FeedRoute.ListEntries], configuration, builder => builder.Services.AddChannelsStore(builder.Configuration));
    }

    internal static string Path(string account) => $"/v1/accounts/{account}/entries";

    private static async Task<string> Page(FrameProgram program, string account, string query = "")
    {
        using var response = await program.Client.GetAsync(Path(account) + query);
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), text);
        Responses.HasContractHeaders(response);
        return text;
    }
}
