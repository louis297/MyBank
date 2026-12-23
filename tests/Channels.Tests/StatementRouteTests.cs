using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Feeds;
using MyBank.Channels.Statements;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH8 R2, R23 to R26 and R28: the statement route in the frame, with a test database behind it.</summary>
public class StatementRouteTests
{
    private const string NotReady = "503 statementNotReady";
    private const string Stopped = "503 feedStopped";
    private const string UnknownStatement = "404 unknownStatement";

    [Test]
    public async Task A_date_that_ended_has_a_statement_with_its_entries_and_its_two_balances()
    {
        var feed = await FirstRun();
        await using var program = await Program(feed);
        var stored = await feed.Stored();
        var days = await feed.Days();

        Assert.That(await Asked(program, feed, "2026-12-05"), Is.EqualTo($"0.00 100.00 {stored[0].EntryId}"));
        Assert.That(await Asked(program, feed, "2026-12-06"), Is.EqualTo($"100.00 120.00 {stored[1].EntryId} {stored[2].EntryId}"));
        Assert.That(await Asked(program, feed, "2026-12-07"), Is.EqualTo("120.00 120.00"));

        var document = XDocument.Parse(await Text(program, feed, "2026-12-06"));
        Assert.That(ValuesOf(document, "MsgId"), Is.EqualTo(new[] { days[1].StatementId }));
        Assert.That(ValuesOf(document, "CreDtTm"), Is.EqualTo(new[] { "2026-12-22T09:30:00Z" }));
        Assert.That(document.Descendants().Where(element => element.Name.LocalName == "Othr").Select(element => element.Value), Is.EqualTo(new[] { feed.Account }));
    }

    [Test]
    public async Task The_open_date_and_every_date_after_it_are_not_ready_though_the_feed_serves_their_entries()
    {
        var feed = await FirstRun();
        await using var program = await Program(feed);
        Assert.That((await feed.Row()).ServingLimit, Is.EqualTo(5));

        foreach (var date in new[] { "2026-12-08", "2026-12-09", "9999-12-31" })
        {
            Assert.That(await Asked(program, feed, date), Is.EqualTo(NotReady), date);
        }
    }

    [Test]
    public async Task A_date_before_the_first_statement_has_none()
    {
        var feed = await FirstRun();
        await using var program = await Program(feed);

        foreach (var date in new[] { "2026-12-04", "0001-01-01" })
        {
            Assert.That(await Asked(program, feed, date), Is.EqualTo(UnknownStatement), date);
        }
    }

    [Test]
    public async Task While_no_check_had_a_business_date_no_date_is_ready()
    {
        var feed = await ServedFeed.OfFourDates(await Store());
        feed.BusinessDate = null;
        await feed.Run();
        await using var program = await Program(feed);

        foreach (var date in new[] { "2026-12-04", "2026-12-06", "2026-12-09" })
        {
            Assert.That(await Asked(program, feed, date), Is.EqualTo(NotReady), date);
        }
    }

    [Test]
    public async Task A_stopped_feed_gives_the_statements_that_are_made_and_says_stopped_for_what_is_not()
    {
        var feed = await FirstRun();
        await using var program = await Program(feed);
        var made = await Text(program, feed, "2026-12-06");
        feed.Canned.Balance = Money.Of(9m, feed.Canned.Currency);
        await feed.RunOn(9);

        Assert.That(await Text(program, feed, "2026-12-06"), Is.EqualTo(made));
        Assert.That(await Asked(program, feed, "2026-12-08"), Is.EqualTo(Stopped));
        Assert.That(await Asked(program, feed, "2026-12-04"), Is.EqualTo(UnknownStatement));

        feed.Canned.Balance = null;
        await feed.Run();

        Assert.That(await Asked(program, feed, "2026-12-08"), Does.StartWith("120.00 125.00 "));
    }

    [Test]
    public async Task A_feed_that_stopped_at_its_first_run_says_stopped_for_every_date()
    {
        var feed = await ServedFeed.OfFourDates(await Store());
        feed.Canned.Balance = Money.Of(9m, feed.Canned.Currency);
        await feed.Run();
        await using var program = await Program(feed);

        foreach (var date in new[] { "2026-12-04", "2026-12-06", "2026-12-09" })
        {
            Assert.That(await Asked(program, feed, date), Is.EqualTo(Stopped), date);
        }
    }

    [TestCase("9900010000002000", "2026-12-06", "accountNumber")]
    [TestCase(null, "2026-02-30", "statementDate")]
    [TestCase(null, "2026-13-01", "statementDate")]
    [TestCase(null, "20261206", "statementDate")]
    [TestCase(null, "2026-12-6", "statementDate")]
    [TestCase(null, "2026-12-06T00:00:00Z", "statementDate")]
    [TestCase(null, "2026-12-06%0A", "statementDate")]
    [TestCase(null, "today", "statementDate")]
    [TestCase(null, "0000-01-01", "statementDate")]
    [TestCase(null, "%D9%A2026-12-06", "statementDate")]
    [TestCase(null, "2026-12-06?format=json", "format")]
    public async Task A_value_outside_its_form_answers_400_before_anything_is_read(string? account, string date, string named)
    {
        // The store is on a server that does not exist: a read would be a fault.
        var nowhere = new SqlConnectionStringBuilder { DataSource = "nowhere.invalid", UserID = "u", Password = "p", ConnectTimeout = 1 }.ConnectionString;
        await using var program = await Program(nowhere, "nobody");

        using var response = await program.Client.GetAsync(Path(account ?? "99-0001-0000002-000", date));

        var body = await Responses.IsError(response, HttpStatusCode.BadRequest, "invalidRequest");
        Assert.That(body.GetProperty("detail").GetString(), Does.Contain($"'{named}'"));
    }

    [Test]
    public async Task The_three_cases_of_an_unknown_account_look_the_same_as_on_the_feed_route()
    {
        var store = await Store();
        var feed = await FirstRun();
        var other = await MadeCustomer(store);
        var (givenToNobody, _) = await StartedFeed(store);
        await using var caller = await Program(feed);
        await using var another = await Program(store, other);

        var bodies = new List<string>();
        foreach (var (program, account) in new[] { (another, feed.Account), (caller, Account()), (caller, givenToNobody) })
        {
            // A date before the first statement: the account comes before the date.
            foreach (var path in new[] { Path(account, "2026-12-04"), Path(account, "2026-12-06"), FeedRouteTests.Path(account) })
            {
                using var response = await program.Client.GetAsync(path);
                var body = await Responses.IsError(response, HttpStatusCode.NotFound, "unknownAccount");
                bodies.Add(body.GetRawText().Replace(body.GetProperty("traceId").GetString()!, "", StringComparison.Ordinal));
            }
        }

        Assert.That(bodies.Distinct().Count(), Is.EqualTo(1), string.Join("\n", bodies));
    }

    [Test]
    public async Task A_request_that_takes_only_json_gets_the_document()
    {
        var feed = await FirstRun();
        await using var program = await Program(feed);
        using var request = new HttpRequestMessage(HttpMethod.Get, Path(feed.Account, "2026-12-06"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await program.Client.SendAsync(request);

        Assert.That((response.StatusCode, response.Content.Headers.ContentType?.ToString()), Is.EqualTo((HttpStatusCode.OK, "application/xml")));
        Responses.HasContractHeaders(response);
    }

    [Test]
    public async Task A_statement_is_the_same_bytes_again_and_after_more_entries_and_another_date_that_ended()
    {
        var feed = await FirstRun();
        await using var program = await Program(feed);
        var dates = new[] { "2026-12-05", "2026-12-06", "2026-12-07" };
        var before = await Task.WhenAll(dates.Select(date => Text(program, feed, date)));

        Assert.That(await Task.WhenAll(dates.Select(date => Text(program, feed, date))), Is.EqualTo(before));

        feed.Time.Advance(TimeSpan.FromHours(1));
        feed.Canned.Credit("6", 1m, booked: ServedFeed.December(9)).Undo("7", "2", booked: ServedFeed.December(9));
        await feed.RunOn(9);

        Assert.That(await feed.Stored(), Has.Count.EqualTo(7));
        Assert.That(await Asked(program, feed, "2026-12-08"), Does.StartWith("120.00 125.00 "));
        Assert.That(await Task.WhenAll(dates.Select(date => Text(program, feed, date))), Is.EqualTo(before));
    }

    [Test]
    public async Task A_statement_is_read_while_a_transaction_holds_the_feeds_row()
    {
        var store = await Store();
        var feed = await FirstRun();
        await using var program = await Program(feed);
        await using var connection = new SqlConnection(store);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = new SqlCommand(
            $"SELECT FeedId FROM channels.Feed WITH (UPDLOCK) WHERE FeedId = {feed.FeedId}; UPDATE channels.Feed SET IntakePosition = N'elsewhere' WHERE FeedId = {feed.FeedId};",
            connection,
            transaction);
        await command.ExecuteNonQueryAsync();

        var read = Asked(program, feed, "2026-12-06");

        Assert.That(await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(4))), Is.SameAs(read), "the read waited for the lock");
        Assert.That(await read, Does.StartWith("100.00 120.00 "));
    }

    [Test]
    public async Task An_entry_of_a_statement_says_of_its_payment_what_the_feed_says_and_that_an_undoing_is_a_reversal()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.Empty(database.Channels);
        using var payments = new PaymentsOfTest(database.Payments);
        feed.Bookings = payments.Known;
        var debit = await payments.Booked(feed.Account);
        feed.Canned.Add(feed.Canned.MovementOf("1", Direction.Credit, 250m, MovementKind.Interest))
            .Add(feed.Canned.MovementOf("2", Direction.Debit, 600m, booking: debit))
            .Add(feed.Canned.MovementOf("3", Direction.Credit, 600m, booking: await payments.ComesBack(debit)))
            .Undo("4", "1");
        await feed.RunOn(6);
        var ids = (await feed.Stored()).Select(entry => entry.EntryId).ToList();
        await using var program = await Program(feed);

        var document = XDocument.Parse(await Text(program, feed, "2026-12-05"));

        const string harbour = "Harbour Supplies Ltd 06-0501-0987654-001";
        Assert.That(document.Descendants().Where(element => element.Name.LocalName == "Ntry").Select(Words), Is.EqualTo(new[]
        {
            $"250.00 CRDT BOOK 2026-12-05 2026-12-05 {ids[0]} interest",
            $"600.00 DBIT BOOK 2026-12-05 2026-12-05 {ids[1]} ordinary pay-1 {harbour} Order 88",
            $"600.00 CRDT BOOK 2026-12-05 2026-12-05 {ids[2]} ordinary pay-1 returnOf {ids[1]} {harbour} Order 88 AC04",
            $"250.00 DBIT true BOOK 2026-12-05 2026-12-05 {ids[3]} interest returnOf {ids[0]}",
        }));
    }

    [Test]
    public async Task A_method_the_route_does_not_have_answers_405_with_the_one_it_has()
    {
        await using var program = await Program(await Store(), "nobody");

        using var response = await program.Client.PostAsync(Path(Account(), "2026-12-06"), content: null);

        await Responses.IsError(response, HttpStatusCode.MethodNotAllowed, "unknownRoute");
        Assert.That(response.Content.Headers.Allow, Is.EqualTo(new[] { "GET" }));
    }

    private static async Task<string> Store() => (await TestRun.SharedDatabase()).Channels;

    /// <summary>"The feed" of the test list, after its first run: the statements of 5, 6 and 7 December are made.</summary>
    private static async Task<ServedFeed> FirstRun()
    {
        var feed = await ServedFeed.OfFourDates(await Store());
        await feed.Run();
        return feed;
    }

    private static async Task<FrameProgram> Program(ServedFeed feed) => await Program(await Store(), feed.Caller);

    /// <summary>A program that serves the statement route and the feed route from the store, with one caller. It has no backend.</summary>
    private static Task<FrameProgram> Program(string channels, string caller) => FrameProgram.Start(
        _ => [FeedRoute.ListEntries, StatementRoute.GetStatement],
        new CredentialsOfTest((caller, FrameProgram.Secret)),
        new Dictionary<string, string?> { ["ConnectionStrings:Channels"] = channels },
        builder => builder.Services.AddChannelsStore(builder.Configuration));

    private static string Path(string account, string date) => $"/v1/accounts/{account}/statements/{date}";

    /// <summary>What the bank answers: the opening balance, the closing balance and the entry ids of a statement that ISO's schema takes, or an error with no detail.</summary>
    private static async Task<string> Asked(FrameProgram program, ServedFeed feed, string date)
    {
        using var response = await program.Client.GetAsync(Path(feed.Account, date));
        if (response.StatusCode != HttpStatusCode.OK)
        {
            using var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var kind = error.RootElement.GetProperty("kind").GetString()!;
            var body = await Responses.IsError(response, response.StatusCode, kind);
            Assert.That(body.TryGetProperty("detail", out _), Is.False);
            return $"{(int)response.StatusCode} {kind}";
        }

        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.That(Iso20022Schema.Faults("camt.053.001.08", bytes), Is.Empty);
        Responses.HasContractHeaders(response);
        var document = XDocument.Load(new MemoryStream(bytes));
        return string.Join(' ', ValuesOf(document, "Bal/Amt").Concat(ValuesOf(document, "AcctSvcrRef")));
    }

    private static async Task<string> Text(FrameProgram program, ServedFeed feed, string date)
    {
        using var response = await program.Client.GetAsync(Path(feed.Account, date));
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), text);
        return text;
    }

    /// <summary>The texts of the elements at the end of the path, in their order.</summary>
    private static IEnumerable<string> ValuesOf(XDocument document, string path) => document.Descendants()
        .Where(element => string.Join('/', element.AncestorsAndSelf().Reverse().Select(step => step.Name.LocalName)).EndsWith($"/{path}", StringComparison.Ordinal))
        .Select(element => element.Value);

    /// <summary>The texts of the elements of an entry, in their order.</summary>
    private static string Words(XElement entry) => string.Join(' ', entry.Descendants().Where(element => !element.HasElements).Select(element => element.Value));
}
