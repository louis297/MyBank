using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using static MyBank.Contract.Tests.PaymentInstructionTests;
using static MyBank.Contract.Tests.ReturnInstructionTests;
using static MyBank.Contract.Tests.StatementFeedTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH8 R2 to R8, R24, R25 and R28: an end-of-day statement as a client sees it, once for each backend. A backend has one
/// business date, and these tests move it: so they have a bank under test of their own, and run one after the other. Each has
/// accounts of its own, and reads every statement through the reference consumer, which holds it to the feed (R32). Every
/// response passes through the check of CH1 R27 and CH8 R31, the version among it.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
[Parallelizable(ParallelScope.Self)]
public sealed class EndOfDayStatementTests(string backend)
{
    private BankUnderTest _bank = null!;

    [OneTimeSetUp]
    public async Task Start() => _bank = await BankUnderTest.Start(backend);

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (_bank is not null)
        {
            await _bank.DisposeAsync();
        }
    }

    [Test]
    public async Task A_date_that_ended_has_a_statement_with_its_entries_and_its_two_balances()
    {
        var today = await _bank.Backend.BusinessDate();
        var account = await _bank.ServedAccount(oldEnough: true);
        await account.Credit(100m);
        await account.Debit(30m, today.AddDays(-1));
        await account.Credit(50.5m);
        await account.Debit(20m);
        var consumer = await PulledToTheEnd(_bank, account, entries: 4);
        AssertNotMade(await consumer.AskStatement(Text(today)), "statementNotReady");

        var date = await EndTheDate(_bank);
        var statement = await StatementOf(consumer, date);

        // The consumer has held each entry to the one of the feed, in every field.
        Assert.That(statement.Entries.Select(stated => stated.Entry), Is.EqualTo(consumer.Entries));
        Assert.That(statement.Entries.Select(stated => (stated.Status, stated.IsReversal)).Distinct(), Is.EqualTo(new[] { ("BOOK", false) }));
        Assert.That(statement.Opening, Is.EqualTo(new ConsumerBalance("0.00", "NZD", "CRDT", date)));
        Assert.That(statement.Closing, Is.EqualTo(new ConsumerBalance("100.50", "NZD", "CRDT", date)));
        Assert.That(statement.Closing.Signed, Is.EqualTo(await account.Balance()));
    }

    [Test]
    public async Task The_open_date_and_the_day_after_it_are_not_ready_while_the_feed_serves_the_entries()
    {
        var today = await _bank.Backend.BusinessDate();
        var account = await _bank.ServedAccount();
        await account.Credit(10m);
        var consumer = await PulledToTheEnd(_bank, account, entries: 1);

        AssertNotMade(await consumer.AskStatement(Text(today)), "statementNotReady");
        AssertNotMade(await consumer.AskStatement(Text(today.AddDays(1))), "statementNotReady");
    }

    [Test]
    public async Task A_date_with_no_entry_has_a_statement_too()
    {
        var account = await _bank.ServedAccount();
        await account.Credit(10m);
        var consumer = await PulledToTheEnd(_bank, account, entries: 1);
        var first = await StatementOf(consumer, await EndTheDate(_bank));

        var second = await StatementOf(consumer, await EndTheDate(_bank));

        Assert.That(second.Entries, Is.Empty);
        Assert.That((second.Opening.Signed, second.Closing.Signed), Is.EqualTo((first.Closing.Signed, first.Closing.Signed)));
        Assert.That(second.StatementId, Is.Not.EqualTo(first.StatementId));
    }

    [Test]
    public async Task The_statements_of_a_row_of_dates_hold_every_entry_once()
    {
        var account = await _bank.ServedAccount();
        await account.Credit(100m);
        await account.Debit(30m);
        var consumer = await PulledToTheEnd(_bank, account, entries: 2);
        var dates = new List<string> { await EndTheDate(_bank), await EndTheDate(_bank) };
        var credit = await account.Credit(5m);
        await consumer.PullUntil(_ => consumer.Entries.Count == 3);
        dates.Add(await EndTheDate(_bank));

        // A backend may refuse a debit that its account does not cover. It undoes a credit whatever is left.
        await account.Debit(71m);
        await account.Undo(credit);
        await consumer.PullUntil(_ => consumer.Entries.Count == 5);
        dates.Add(await EndTheDate(_bank));

        // The consumer refuses an opening balance that is not the closing balance of the date before.
        var statements = new List<ConsumerStatement>();
        foreach (var date in dates)
        {
            statements.Add(await StatementOf(consumer, date));
        }

        Assert.That(statements.Select(statement => statement.Entries.Count), Is.EqualTo(new[] { 2, 0, 1, 2 }));
        Assert.That(statements.SelectMany(statement => statement.Entries).Select(stated => stated.Entry), Is.EqualTo(consumer.Entries));
        Assert.That(statements.Select(statement => statement.Closing.Signed), Is.EqualTo(new[] { 70m, 70m, 75m, -1m }));
        Assert.That(statements[^1].Closing, Is.EqualTo(new ConsumerBalance("1.00", "NZD", "DBIT", dates[^1])));
    }

    [Test]
    public async Task A_movement_dated_in_the_past_is_in_the_statement_of_the_date_it_was_booked()
    {
        var account = await _bank.ServedAccount(oldEnough: true);
        await account.Credit(10m);
        var consumer = await PulledToTheEnd(_bank, account, entries: 1);
        var first = await EndTheDate(_bank);
        var before = await consumer.StatementOnceThere(first);
        var valueDate = (await _bank.Backend.BusinessDate()).AddDays(-3);
        await account.Credit(1m, valueDate);
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);

        var second = await EndTheDate(_bank);
        var statement = await StatementOf(consumer, second);

        Assert.That(statement.Entries.Select(stated => (stated.Entry.Amount, stated.Entry.BookingDate, stated.Entry.ValueDate)), Is.EqualTo(new[] { ("1.00", second, Text(valueDate)) }));
        await AssertTheSameBytes(consumer, first, before);
    }

    [Test]
    public async Task An_undoing_is_a_reversal_in_the_statement_of_the_date_it_was_made()
    {
        var account = await _bank.ServedAccount();
        await account.Credit(100m);
        var movement = await account.Credit(50m);
        var consumer = await PulledToTheEnd(_bank, account, entries: 2);
        var first = await EndTheDate(_bank);
        var before = await consumer.StatementOnceThere(first);
        await account.Undo(movement);
        await consumer.PullUntil(_ => consumer.Entries.Count == 3);

        var statement = await StatementOf(consumer, await EndTheDate(_bank));

        var undoing = statement.Entries.Single();
        Assert.That(
            (undoing.IsReversal, undoing.Entry.Direction, undoing.Entry.Amount, undoing.Entry.ReturnOf, undoing.Entry.ReturnReason),
            Is.EqualTo((true, "DBIT", "50.00", consumer.Entries[1].EntryId, (string?)null)));
        await AssertTheSameBytes(consumer, first, before);
        Assert.That(before.Statement!.Entries.Select(stated => stated.Entry.EntryId), Does.Contain(undoing.Entry.ReturnOf));
    }

    [Test]
    public async Task Interest_and_tax_have_their_kinds()
    {
        var account = await _bank.ServedAccount(paysInterest: true);
        await account.Credit(1000m);
        var paid = await account.PayInterest();
        var consumer = await PulledToTheEnd(_bank, account, entries: 3);

        var statement = await StatementOf(consumer, await EndTheDate(_bank));

        // The business date may have moved on between the credit and the interest, and then the credit is in an earlier statement.
        Assert.That(
            statement.Entries.Select(stated => stated.Entry).Where(entry => entry.Kind != "ordinary").Select(entry => (entry.Direction, ConsumerPage.Number(entry.Amount), entry.Kind)),
            Is.EqualTo(new[] { ("CRDT", paid.Interest, "interest"), ("DBIT", paid.Tax, "tax") }));
    }

    [Test]
    public async Task Payments_say_in_the_statement_what_they_say_in_the_feed()
    {
        var account = await _bank.ServedAccount();
        var consumer = _bank.Consumer(account.Number);
        var (inward, _) = await Arrived(_bank, account, consumer);
        var instruction = Instruction("100.00");
        var payment = await Accepted(consumer, instruction);
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        await _bank.SettleAWindow();
        await _bank.ComesBack(payment.PaymentId);
        await _bank.SettleAWindow();
        await consumer.PullUntil(_ => consumer.CameBack.Count == 1);
        var back = Return(inward);
        await Accepted(consumer, back);
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);

        var statement = await StatementOf(consumer, await EndTheDate(_bank));

        var payer = new ConsumerCounterparty("Aroha Ngāta", BankUnderTest.PayerAccount);
        var debit = consumer.Entries[1].EntryId;
        Assert.That(
            statement.Entries.Select(stated => (stated.Entry.Direction, stated.Entry.Counterparty, stated.Entry.EndToEndId, stated.Entry.ReturnOf, stated.Entry.ReturnReason, stated.IsReversal)),
            Is.EqualTo(new[]
            {
                ("CRDT", payer, (string?)null, (string?)null, (string?)null, false),
                ("DBIT", instruction.Payee, instruction.InstructionId, null, null, false),
                ("CRDT", instruction.Payee, instruction.InstructionId, debit, "AC04", false),
                ("DBIT", payer, back.InstructionId, inward.EntryId, "MS02", false),
            }));
        Assert.That(statement.Closing.Signed, Is.Zero);
    }

    [Test]
    public async Task An_account_in_another_currency_has_a_statement_in_that_currency()
    {
        var account = await _bank.ServedAccount("USD");
        await account.Credit(7m);
        var consumer = await PulledToTheEnd(_bank, account, entries: 1);

        var statement = await StatementOf(consumer, await EndTheDate(_bank));

        Assert.That(
            new[] { statement.Currency, statement.Opening.Currency, statement.Closing.Currency, statement.Entries.Single().Entry.Currency },
            Is.All.EqualTo("USD"));
    }

    [Test]
    public async Task The_same_statement_is_given_again_and_to_another_credential_and_after_later_dates()
    {
        var account = await _bank.ServedAccount();
        await account.Credit(10m);
        await account.Debit(3m);
        var consumer = await PulledToTheEnd(_bank, account, entries: 2);
        var date = await EndTheDate(_bank);
        var first = await consumer.StatementOnceThere(date);

        await AssertTheSameBytes(consumer, date, first);
        await consumer.StatementOnceThere(await EndTheDate(_bank));
        await consumer.StatementOnceThere(await EndTheDate(_bank));
        await AssertTheSameBytes(consumer, date, first);

        consumer.GiveSecret((await _bank.Issue(BankUnderTest.First)).Secret);
        await AssertTheSameBytes(consumer, date, first);
    }

    [Test]
    public async Task A_date_before_the_first_statement_is_unknown_and_stays_so()
    {
        var before = Text((await _bank.Backend.BusinessDate()).AddDays(-1));
        var account = await _bank.ServedAccount();
        await account.Credit(10m);
        var consumer = await PulledToTheEnd(_bank, account, entries: 1);
        await consumer.PullUntil(got => got.Page?.CheckedDateTime is not null);
        AssertUnknown(await consumer.AskStatement(before));

        for (var n = 0; n < 2; n++)
        {
            await consumer.StatementOnceThere(await EndTheDate(_bank));
            AssertUnknown(await consumer.AskStatement(before));
        }

        static void AssertUnknown(Stated got) => Assert.That((got.Status, got.Kind), Is.EqualTo(((HttpStatusCode?)HttpStatusCode.NotFound, "unknownStatement")), got.ToString());
    }

    [Test]
    public async Task An_account_that_the_caller_may_not_use_is_unknown_and_the_answer_does_not_say_why()
    {
        var ofSecond = await _bank.ServedAccount(customer: BankUnderTest.Second);
        await ofSecond.Credit(3m);
        var givenToNobody = await _bank.Backend.NewAccount();
        await _bank.StartFeed(givenToNobody);
        var second = _bank.Consumer(ofSecond.Number, BankUnderTest.Second);
        await second.PullUntil(_ => second.Entries.Count == 1);
        var date = await EndTheDate(_bank);
        await StatementOf(second, date);

        var bodies = new List<string>();
        foreach (var number in new[] { "99-0001-9999999-000", givenToNobody.Number, ofSecond.Number })
        {
            var (status, body) = await Get($"/v1/accounts/{number}/statements/{date}");
            Assert.That((status, body["kind"]!.GetValue<string>()), Is.EqualTo((HttpStatusCode.NotFound, "unknownAccount")));
            body.Remove("traceId");
            bodies.Add(body.ToJsonString());
        }

        Assert.That(bodies.Distinct().Count(), Is.EqualTo(1), string.Join("\n", bodies));
    }

    [Test]
    public async Task A_request_outside_its_form_is_invalid()
    {
        var statements = $"/v1/accounts/{(await _bank.ServedAccount()).Number}/statements";

        foreach (var request in new[]
        {
            $"{statements}/2026-02-30", $"{statements}/20261206", $"{statements}/2026-12-06?format=json", "/v1/accounts/9900010000002000/statements/2026-12-06",
        })
        {
            var (status, body) = await Get(request);
            Assert.That((status, body["kind"]!.GetValue<string>()), Is.EqualTo((HttpStatusCode.BadRequest, "invalidRequest")), request);
            Assert.That(body["detail"], Is.Not.Null, request);
        }
    }

    [Test]
    public async Task A_stopped_feed_says_so_for_a_date_that_is_not_made_and_gives_the_one_before()
    {
        var account = await _bank.ServedAccount();
        await account.Credit(100m);
        var consumer = await PulledToTheEnd(_bank, account, entries: 1);
        var made = await EndTheDate(_bank);
        var before = await consumer.StatementOnceThere(made);
        await account.DifferBy(0.01m);
        await account.Debit(20m);

        var date = await EndTheDate(_bank);
        AssertNotMade(await consumer.AskStatementUntil(date, got => got.Kind == "feedStopped"), "feedStopped");
        for (var n = 0; n < 3; n++)
        {
            AssertNotMade(await consumer.AskStatement(date), "feedStopped");
        }

        await AssertTheSameBytes(consumer, made, before);

        await account.PutRight();
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);
        var statement = await StatementOf(consumer, date);
        Assert.That(statement.Entries.Select(stated => (stated.Entry.Direction, stated.Entry.Amount)), Is.EqualTo(new[] { ("DBIT", "20.00") }));
    }

    [Test]
    public async Task No_credential_answers_401_and_a_method_that_the_route_does_not_have_405()
    {
        var path = $"/v1/accounts/{(await _bank.ServedAccount()).Number}/statements/{Text(await _bank.Backend.BusinessDate())}";
        using var get = new HttpRequestMessage(HttpMethod.Get, path);
        using var unauthenticated = await _bank.Send((AuthenticationHeaderValue?)null, get, BankUnderTest.GetStatement);
        Assert.That((unauthenticated.StatusCode, await KindOf(unauthenticated)), Is.EqualTo((HttpStatusCode.Unauthorized, "unauthenticated")));

        using var post = new HttpRequestMessage(HttpMethod.Post, path);
        using var response = await _bank.Send(BankUnderTest.First, post, operation: null);
        Assert.That((response.StatusCode, await KindOf(response)), Is.EqualTo((HttpStatusCode.MethodNotAllowed, "unknownRoute")));
        Assert.That(response.Content.Headers.Allow, Is.EqualTo(new[] { "GET" }));

        static async Task<string> KindOf(HttpResponseMessage response) => JsonNode.Parse(await response.Content.ReadAsStringAsync())!["kind"]!.GetValue<string>();
    }

    /// <summary>The business date of the backend ends: it has the day after. Gives back the date that ended, as it is written.</summary>
    internal static async Task<string> EndTheDate(BankUnderTest bank)
    {
        var date = await bank.Backend.BusinessDate();
        await bank.Backend.SetBusinessDate(date.AddDays(1));
        return Text(date);
    }

    /// <summary>The statement of a date that has ended, once it is there. It names the consumer's account and the date.</summary>
    internal static async Task<ConsumerStatement> StatementOf(ReferenceConsumer consumer, string date)
    {
        var statement = (await consumer.StatementOnceThere(date)).Statement!;
        Assert.That((statement.Account, statement.Opening.Date, statement.Closing.Date), Is.EqualTo((consumer.Account, date, date)));
        Assert.That(statement.MessageId, Is.EqualTo(statement.StatementId));
        return statement;
    }

    internal static async Task AssertTheSameBytes(ReferenceConsumer consumer, string date, Stated before)
    {
        var again = await consumer.AskStatement(date);
        Assert.That(again.Statement, Is.Not.Null, again.ToString());
        Assert.That(again.Body, Is.EqualTo(before.Body), date);
    }

    internal static void AssertNotMade(Stated got, string kind) =>
        Assert.That((got.Status, got.Kind), Is.EqualTo(((HttpStatusCode?)HttpStatusCode.ServiceUnavailable, kind)), got.ToString());

    internal static string Text(DateOnly date) => $"{date:yyyy-MM-dd}";

    private async Task<(HttpStatusCode Status, JsonObject Body)> Get(string uri)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _bank.Send(BankUnderTest.First, request, BankUnderTest.GetStatement);
        return (response.StatusCode, (JsonObject)JsonNode.Parse(await response.Content.ReadAsStringAsync())!);
    }
}
