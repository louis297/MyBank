using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH4 R2 to R7 and R10 to R13: a payment instruction as a client sees it, once for each backend, in the bank under test
/// that the tests share. Each test has accounts of its own, and sends and pulls with the reference consumer. Every
/// response passes through the check of CH1 R27 and CH3 R33, and holds no booking reference and no backend's name.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class PaymentInstructionTests(string backend)
{
    private static readonly ConsumerCounterparty Payee = new("Harbour Supplies Ltd", "06-0501-0987654-001");

    [Test]
    public async Task An_accepted_instruction_is_a_debit_entry_that_says_whom_it_pays()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var instruction = Instruction();

        await Accepted(consumer, instruction);
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);

        var entry = consumer.Entries[^1];
        Assert.That(
            (entry.Direction, entry.Amount, entry.Currency, entry.EndToEndId, entry.Counterparty, entry.Reference, entry.Kind, entry.ReturnOf),
            Is.EqualTo(("DBIT", "600.00", "NZD", instruction.InstructionId, Payee, "Order 88", "ordinary", (string?)null)));
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("400.00"));
        Assert.That(await account.Balance(), Is.EqualTo(400m));
        await consumer.AskAgainForAll();
    }

    [Test]
    public async Task The_same_instruction_again_gets_the_same_answer_and_there_is_one_debit()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var instruction = Instruction();
        var first = await Accepted(consumer, instruction);

        for (var n = 0; n < 9; n++)
        {
            Assert.That(await Accepted(consumer, instruction), Is.EqualTo(first));
        }

        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));

        // A later instruction's entry has come, and there is still one of the first.
        await Accepted(consumer, Instruction("1.00"));
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        Assert.That(consumer.Entries.Count(entry => entry.EndToEndId == instruction.InstructionId), Is.EqualTo(1));
        Assert.That(consumer.Entries, Has.Count.EqualTo(3));
    }

    [Test]
    public async Task The_same_instruction_written_another_way_gets_the_same_answer()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var instruction = Instruction();
        var first = await Accepted(consumer, instruction);

        Assert.That(await Accepted(consumer, instruction with { Amount = "600.0000" }), Is.EqualTo(first));
        var turned = $$"""
            { "reference": "Order 88", "payee": { "account": "{{Payee.Account}}", "name": "{{Payee.Name}}" },
              "amount": { "currency": "NZD", "amount": "600.00" }, "instructionId": "{{instruction.InstructionId}}" }
            """;
        Assert.That((await consumer.Send(instruction, Encoding.UTF8.GetBytes(turned))).Answer, Is.EqualTo(first));

        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
    }

    [Test]
    public async Task An_instruction_id_used_with_other_content_is_refused_and_the_first_is_untouched()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var (other, ofOther) = await Funded(bank);
        var instruction = Instruction();
        var first = await Accepted(consumer, instruction);

        foreach (var (by, changed) in new[]
        {
            (consumer, instruction with { Amount = "600.01" }),
            (consumer, instruction with { Payee = Payee with { Account = "06-0501-0987654-002" } }),
            (consumer, instruction with { Reference = null }),
            (ofOther, instruction),
        })
        {
            var sent = await by.Send(changed);
            Assert.That((sent.Status, sent.Kind), Is.EqualTo((HttpStatusCode.Conflict, "instructionIdReused")), changed.ToString());
            Assert.That(await Accepted(consumer, instruction), Is.EqualTo(first));
        }

        Assert.That((await account.MovementsAskedFor(), await other.MovementsAskedFor()), Is.EqualTo((1, 0)));
    }

    [Test]
    public async Task An_instruction_past_the_balance_is_rejected_for_good_and_its_id_is_used_up()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var instruction = Instruction("1000.01");

        var rejected = await consumer.Send(instruction);
        Assert.That((rejected.Answer?.Answer, rejected.Answer?.RejectionReason), Is.EqualTo(("rejected", "AM04")), rejected.ToString());

        await account.Credit(500m);
        Assert.That((await consumer.Send(instruction)).Answer, Is.EqualTo(rejected.Answer));

        // The same amount under a new id. The reference consumer refuses an entry of the rejected one.
        await Accepted(consumer, Instruction("1000.01"));
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        Assert.That((await consumer.Pull()).Page!.Entries, Is.Empty);
        Assert.That(consumer.Entries.Select(entry => entry.EndToEndId), Has.None.EqualTo(instruction.InstructionId));
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
    }

    [Test]
    public async Task An_instruction_id_is_one_corporate_customers()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (_, first) = await Funded(bank);
        var (ofSecond, second) = await Funded(bank, customer: BankUnderTest.Second);
        var instruction = Instruction();

        var one = await Accepted(first, instruction);
        var other = await Accepted(second, instruction);

        Assert.That(other.PaymentId, Is.Not.EqualTo(one.PaymentId));
        Assert.That(await ofSecond.MovementsAskedFor(), Is.EqualTo(1));
    }

    [Test]
    public async Task An_account_that_the_caller_may_not_use_is_unknown_and_nothing_is_booked()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (ofFirst, _) = await Funded(bank);
        var (ofSecond, _) = await Funded(bank, customer: BankUnderTest.Second);
        var noFeed = await bank.Backend.NewAccount();
        await noFeed.Credit(1000m);

        var bodies = new List<string>();
        foreach (var account in new[] { ofSecond, noFeed })
        {
            var (status, body) = await Post(bank, account, Instruction().Body());
            Assert.That((status, body["kind"]!.GetValue<string>()), Is.EqualTo((HttpStatusCode.NotFound, "unknownAccount")));
            body.Remove("traceId");
            bodies.Add(body.ToJsonString());
        }

        Assert.That(bodies.Distinct().Count(), Is.EqualTo(1), string.Join("\n", bodies));
        foreach (var account in new[] { ofFirst, ofSecond, noFeed })
        {
            Assert.That(await account.MovementsAskedFor(), Is.Zero);
        }
    }

    private static IEnumerable<TestCaseData> InvalidRequests()
    {
        yield return Case("a field executionDate", HttpStatusCode.BadRequest, body => body["executionDate"] = "2026-12-22");
        yield return Case("no payee", HttpStatusCode.BadRequest, body => body.Remove("payee"));
        yield return Case("an amount of 0", HttpStatusCode.BadRequest, body => body["amount"]!["amount"] = "0");
        yield return Case("an amount of 10.505", HttpStatusCode.BadRequest, body => body["amount"]!["amount"] = "10.505");
        yield return Case("an amount that is a number", HttpStatusCode.BadRequest, body => body["amount"]!["amount"] = 600);
        yield return Case("a reference that is null", HttpStatusCode.BadRequest, body => body["reference"] = null);
        yield return Case("an amount in USD", HttpStatusCode.BadRequest, body => body["amount"]!["currency"] = "USD");
        yield return Case("a query parameter", HttpStatusCode.BadRequest, _ => { }, query: "?force=true");
        yield return Case("text/plain", HttpStatusCode.UnsupportedMediaType, _ => { }, contentType: "text/plain");
        yield return Case("a body of 70,000 bytes", HttpStatusCode.RequestEntityTooLarge, body => body["reference"] = new string('a', 70_000));

        static TestCaseData Case(string name, HttpStatusCode status, Action<JsonObject> change, string query = "", string contentType = "application/json") =>
            new TestCaseData(status, change, query, contentType).SetName($"{{m}}: {name}");
    }

    [TestCaseSource(nameof(InvalidRequests))]
    public async Task An_invalid_request_uses_nothing_up(HttpStatusCode status, Action<JsonObject> change, string query, string contentType)
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var instruction = Instruction();
        var changed = (JsonObject)JsonNode.Parse(instruction.Body())!;
        change(changed);

        var (got, body) = await Post(bank, account, Encoding.UTF8.GetBytes(changed.ToJsonString()), query, contentType);

        Assert.That((got, body["kind"]!.GetValue<string>()), Is.EqualTo((status, "invalidRequest")));
        await Accepted(consumer, instruction);
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
    }

    /// <summary>CH11 R11: the description has at most 21 characters.</summary>
    [Test]
    public async Task An_amount_of_22_characters_is_invalid_and_the_id_is_still_good()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var instruction = Instruction("10.50");
        var tooLong = "10.5" + new string('0', 18);

        var (status, body) = await Post(bank, account, (instruction with { Amount = tooLong }).Body());

        Assert.That((tooLong.Length, status, body["kind"]!.GetValue<string>()), Is.EqualTo((22, HttpStatusCode.BadRequest, "invalidRequest")));
        await Accepted(consumer, instruction);
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
    }

    [Test]
    public async Task A_stopped_feed_takes_instructions_and_gives_their_entries_when_it_is_put_right()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        await account.DifferBy(0.01m);
        await consumer.PullUntil(got => got.Kind == "feedStopped");

        await Accepted(consumer, Instruction());
        for (var n = 0; n < 3; n++)
        {
            Assert.That((await consumer.Pull()).Kind, Is.EqualTo("feedStopped"));
            await Task.Delay(500);
        }

        await account.PutRight();
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("400.00"));
    }

    [Test]
    public async Task An_instruction_in_another_currency_is_an_entry_of_that_account_alone()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (_, ofNzd) = await Funded(bank);
        var (_, ofUsd) = await Funded(bank, "USD");

        await Accepted(ofUsd, Instruction() with { Currency = "USD" });
        await ofUsd.PullUntil(_ => ofUsd.AcceptedWithNoEntry.Count == 0);

        Assert.That((ofUsd.Entries[^1].Currency, ofUsd.LastPage!.Balance), Is.EqualTo(("USD", "400.00")));
        Assert.That((await ofNzd.Pull()).Page!.Entries, Is.Empty);
    }

    [Test]
    public async Task A_method_that_the_route_does_not_have_answers_405()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();
        using var request = new HttpRequestMessage(HttpMethod.Get, Route(account));

        using var response = await bank.Send(BankUnderTest.First, request, operation: null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
        Assert.That(response.Content.Headers.Allow, Is.EqualTo(new[] { "POST" }));
        Assert.That(JsonNode.Parse(await response.Content.ReadAsStringAsync())!["kind"]!.GetValue<string>(), Is.EqualTo("unknownRoute"));
    }

    /// <summary>The instruction of the test list, under an instruction id that no other test has.</summary>
    internal static ConsumerInstruction Instruction(string amount = "600.00") => new(Guid.NewGuid().ToString("N"), amount, "NZD", Payee, "Order 88");

    /// <summary>A served account that a credit of 1,000.00 is on, and its reference consumer, which has pulled that entry.</summary>
    internal static async Task<(ITestAccount Account, ReferenceConsumer Consumer)> Funded(BankUnderTest bank, string currency = "NZD", string customer = BankUnderTest.First)
    {
        var account = await bank.ServedAccount(currency, customer);
        await account.Credit(1000m);
        var consumer = bank.Consumer(account.Number, customer);
        await consumer.PullUntil(_ => consumer.Entries.Count == 1);
        return (account, consumer);
    }

    /// <summary>Sends an instruction that is accepted, and gives back its answer.</summary>
    internal static async Task<ConsumerAnswer> Accepted(ReferenceConsumer consumer, ConsumerSending instruction)
    {
        var sent = await consumer.Send(instruction);
        Assert.That((sent.Status, sent.Answer?.Answer), Is.EqualTo((HttpStatusCode.OK, "accepted")), sent.ToString());
        return sent.Answer!;
    }

    private static string Route(ITestAccount account) => $"/v1/accounts/{account.Number}/payment-instructions";

    private static async Task<(HttpStatusCode Status, JsonObject Body)> Post(
        BankUnderTest bank, ITestAccount account, byte[] body, string query = "", string contentType = "application/json")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route(account) + query) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var response = await bank.Send(BankUnderTest.First, request, BankUnderTest.SendPaymentInstruction);
        return (response.StatusCode, (JsonObject)JsonNode.Parse(await response.Content.ReadAsStringAsync())!);
    }
}
