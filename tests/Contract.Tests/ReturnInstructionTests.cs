using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using static MyBank.Contract.Tests.PaymentInstructionTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH6 R2 to R7 and R37: an inward payment that goes back, as a client sees it, once for each backend. Each test has accounts of
/// its own, and sends and pulls with the reference consumer, which holds every entry to CH6 R39. A window takes what every test
/// of the bank has waiting, so a test of what comes before a window has a bank of its own.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class ReturnInstructionTests(string backend)
{
    [Test]
    public async Task An_accepted_return_instruction_is_a_debit_entry_that_returns_the_credit_and_needs_no_window()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var (credit, _) = await Arrived(bank, account, consumer);
        var instruction = Return(credit);

        await Accepted(consumer, instruction);
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);

        AssertWentBack(consumer.Entries[^1], credit, "MS02", instruction.InstructionId);
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("1000.00"));
        Assert.That(await account.Balance(), Is.EqualTo(1000m));
        Assert.That(consumer.WentBack, Is.EquivalentTo(new Dictionary<string, (string, string?)> { [credit.EntryId] = ("MS02", instruction.InstructionId) }));
        await consumer.AskAgainForAll();
    }

    [Test]
    public async Task The_same_return_instruction_again_gets_the_same_answer_and_there_is_one_debit()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var (credit, _) = await Arrived(bank, account, consumer);
        var instruction = Return(credit);
        var first = await Accepted(consumer, instruction);

        for (var n = 0; n < 9; n++)
        {
            Assert.That(await Accepted(consumer, instruction), Is.EqualTo(first));
        }

        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(2), "the credit and one debit");
        await AssertNoMoreThan(3, account, consumer);
        Assert.That(consumer.Entries.Count(entry => entry.EndToEndId == instruction.InstructionId), Is.EqualTo(1));
    }

    [Test]
    public async Task An_instruction_id_used_with_other_content_or_for_the_other_kind_is_refused_and_the_first_is_untouched()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var (_, ofOther) = await Funded(bank);
        var (credit, _) = await Arrived(bank, account, consumer);
        var (second, _) = await Arrived(bank, account, consumer);
        var instruction = Return(credit);
        var first = await Accepted(consumer, instruction);
        var payment = Instruction("1.00");
        var ofThePayment = await Accepted(consumer, payment);

        foreach (var (by, changed) in new (ReferenceConsumer, ConsumerSending)[]
        {
            (consumer, instruction with { ReturnOf = second.EntryId }),
            (ofOther, instruction),
            (consumer, payment with { InstructionId = instruction.InstructionId }),
            (consumer, new ConsumerReturnInstruction(payment.InstructionId, second.EntryId)),
        })
        {
            var sent = await by.Send(changed);
            Assert.That((sent.Status, sent.Kind), Is.EqualTo((HttpStatusCode.Conflict, "instructionIdReused")), changed.ToString());
            Assert.That(await Accepted(consumer, instruction), Is.EqualTo(first));
            Assert.That(await Accepted(consumer, payment), Is.EqualTo(ofThePayment));
        }
    }

    [Test]
    public async Task What_is_no_inward_payment_of_the_account_is_rejected_for_good_and_nothing_is_booked()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var (other, ofOther) = await Funded(bank);
        var (onTheOther, _) = await Arrived(bank, other, ofOther);
        var (credit, _) = await Arrived(bank, account, consumer);
        await Accepted(consumer, Return(credit));
        var payment = await Accepted(consumer, Instruction());
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        await bank.SettleAWindow();
        await bank.ComesBack(payment.PaymentId);
        await bank.SettleAWindow();
        await consumer.PullUntil(_ => consumer.CameBack.Count == 1);
        var ofThePayment = consumer.Entries.Single(entry => entry is { Direction: "DBIT", ReturnOf: null });
        var cameBack = consumer.Entries.Single(entry => entry is { Direction: "CRDT", ReturnOf: not null });
        var wentBack = consumer.Entries.Single(entry => entry is { Direction: "DBIT", ReturnOf: not null });
        var booked = await account.MovementsAskedFor();

        foreach (var returnOf in new[]
        {
            Guid.NewGuid().ToString("N"), consumer.Entries[0].EntryId, ofThePayment.EntryId, cameBack.EntryId, wentBack.EntryId, onTheOther.EntryId,
        })
        {
            var instruction = new ConsumerReturnInstruction(Guid.NewGuid().ToString("N"), returnOf);
            var answer = await Rejected(consumer, instruction, "AG09");
            Assert.That(await Rejected(consumer, instruction, "AG09"), Is.EqualTo(answer));
        }

        // The reference consumer refuses an entry of a rejected instruction.
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(booked));
        await Accepted(consumer, Instruction("1.00"));
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        Assert.That((await consumer.Pull()).Page!.Entries, Is.Empty);
    }

    [Test]
    public async Task An_inward_payment_goes_back_once()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var (credit, _) = await Arrived(bank, account, consumer);
        await Accepted(consumer, Return(credit));

        await Rejected(consumer, Return(credit), "FF12");

        await AssertNoMoreThan(3, account, consumer);
        Assert.That(consumer.Entries.Count(entry => entry.ReturnOf == credit.EntryId), Is.EqualTo(1));
    }

    [Test]
    public async Task What_the_account_does_not_hold_is_rejected_for_good_and_a_new_instruction_may_send_it_back_later()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer, credit, _) = await PaidOut(bank);
        var instruction = Return(credit);
        var answer = await Rejected(consumer, instruction, "AM04");
        Assert.That(await Rejected(consumer, instruction, "AM04"), Is.EqualTo(answer));

        await Arrived(bank, account, consumer);

        Assert.That(await Rejected(consumer, instruction, "AM04"), Is.EqualTo(answer));
        await Accepted(consumer, Return(credit));
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("50.00"));
    }

    [Test]
    public async Task A_recall_is_a_debit_entry_with_no_end_to_end_id_and_the_client_can_no_longer_send_the_payment_back()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        await Arrived(bank, account, consumer);
        var (credit, inwardPaymentId) = await Arrived(bank, account, consumer, reference: null);
        var request = Guid.NewGuid().ToString("N");
        var booked = await account.MovementsAskedFor();

        Assert.That(await bank.Recall(inwardPaymentId, request), Is.EqualTo("recalled"));
        await consumer.PullUntil(_ => consumer.WentBack.Count == 1);

        AssertWentBack(consumer.Entries[^1], credit, "FOCR", endToEndId: null);
        Assert.That(credit.Reference, Is.Null);
        Assert.That(await bank.Recall(inwardPaymentId, request), Is.EqualTo("recalled"));
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(booked + 1));
        await Rejected(consumer, Return(credit), "FF12");
    }

    [Test]
    public async Task A_recall_of_what_the_client_sent_back_books_nothing()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var (credit, inwardPaymentId) = await Arrived(bank, account, consumer);
        await Accepted(consumer, Return(credit));

        Assert.That(await bank.Recall(inwardPaymentId), Is.EqualTo("alreadyReturned"));

        await AssertNoMoreThan(3, account, consumer);
    }

    [Test]
    public async Task What_has_not_arrived_is_not_recalled_and_the_same_request_recalls_it_when_it_has()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        var inwardPaymentId = await bank.Inject(account);
        var request = Guid.NewGuid().ToString("N");
        Assert.That(await bank.Recall(inwardPaymentId, request), Is.EqualTo("notArrived waiting"));

        await bank.SettleAWindow();

        Assert.That(await bank.Recall(inwardPaymentId, request), Is.EqualTo("recalled"));
        await consumer.PullUntil(_ => consumer.WentBack.Count == 1);
    }

    [Test]
    public async Task A_recall_that_is_not_covered_stands_and_the_client_may_still_send_the_payment_back()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer, credit, inwardPaymentId) = await PaidOut(bank);
        var request = Guid.NewGuid().ToString("N");
        Assert.That(await bank.Recall(inwardPaymentId, request), Is.EqualTo("notCovered"));

        await Arrived(bank, account, consumer);

        Assert.That(await bank.Recall(inwardPaymentId, request), Is.EqualTo("notCovered"));
        await Accepted(consumer, Return(credit));
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        Assert.That(consumer.WentBack.Values.Select(back => back.Reason), Is.EqualTo(new[] { "MS02" }));
    }

    [Test]
    public async Task An_account_that_the_caller_may_not_use_is_unknown()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (ofFirst, consumer) = await Funded(bank);
        var (credit, _) = await Arrived(bank, ofFirst, consumer);
        var ofSecond = await bank.ServedAccount(customer: BankUnderTest.Second);
        var noFeed = await bank.Backend.NewAccount();

        var bodies = new List<string>();
        foreach (var (credential, account) in new[] { (BankUnderTest.First, ofSecond), (BankUnderTest.First, noFeed), (BankUnderTest.Nobody, ofFirst) })
        {
            var (status, body) = await Post(bank, account, Return(credit).Body(), credential: credential);
            Assert.That((status, body["kind"]!.GetValue<string>()), Is.EqualTo((HttpStatusCode.NotFound, "unknownAccount")));
            body.Remove("traceId");
            bodies.Add(body.ToJsonString());
        }

        Assert.That(bodies.Distinct().Count(), Is.EqualTo(1), string.Join("\n", bodies));
        Assert.That(await ofFirst.MovementsAskedFor(), Is.EqualTo(1));
    }

    [Test]
    public async Task Another_corporate_customer_cannot_send_back_what_is_not_its_own()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (ofFirst, first) = await Funded(bank);
        var (_, second) = await Funded(bank, customer: BankUnderTest.Second);
        var (credit, _) = await Arrived(bank, ofFirst, first);

        await Rejected(second, Return(credit), "AG09");

        await AssertNoMoreThan(2, ofFirst, first);
    }

    private static IEnumerable<TestCaseData> InvalidRequests()
    {
        yield return Case("a field payee", HttpStatusCode.BadRequest, body => body["payee"] = new JsonObject { ["name"] = "Aroha Ngāta", ["account"] = BankUnderTest.PayerAccount });
        yield return Case("a field amount", HttpStatusCode.BadRequest, body => body["amount"] = new JsonObject { ["amount"] = "250.00", ["currency"] = "NZD" });
        yield return Case("no returnOf", HttpStatusCode.BadRequest, body => body.Remove("returnOf"));
        yield return Case("a returnOf of 36 characters", HttpStatusCode.BadRequest, body => body["returnOf"] = new string('a', 36));
        yield return Case("a returnOf that is null", HttpStatusCode.BadRequest, body => body["returnOf"] = null);
        yield return Case("a query parameter", HttpStatusCode.BadRequest, _ => { }, query: "?force=true");
        yield return Case("text/plain", HttpStatusCode.UnsupportedMediaType, _ => { }, contentType: "text/plain");
        yield return Case("a body of 70,000 bytes", HttpStatusCode.RequestEntityTooLarge, body => body["returnOf"] = new string('a', 70_000));

        static TestCaseData Case(string name, HttpStatusCode status, Action<JsonObject> change, string query = "", string contentType = "application/json") =>
            new TestCaseData(status, change, query, contentType).SetName($"{{m}}: {name}");
    }

    [TestCaseSource(nameof(InvalidRequests))]
    public async Task An_invalid_request_uses_nothing_up(HttpStatusCode status, Action<JsonObject> change, string query, string contentType)
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var (credit, _) = await Arrived(bank, account, consumer);
        var instruction = Return(credit);
        var changed = (JsonObject)JsonNode.Parse(instruction.Body())!;
        change(changed);

        var (got, body) = await Post(bank, account, Encoding.UTF8.GetBytes(changed.ToJsonString()), query, contentType);

        Assert.That((got, body["kind"]!.GetValue<string>()), Is.EqualTo((status, "invalidRequest")));
        await Accepted(consumer, instruction);
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(2));
    }

    [Test]
    public async Task A_stopped_feed_takes_return_instructions_and_gives_their_entries_when_it_is_put_right()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var (credit, _) = await Arrived(bank, account, consumer);
        await account.DifferBy(0.01m);
        await consumer.PullUntil(got => got.Kind == "feedStopped");

        await Accepted(consumer, Return(credit));
        for (var n = 0; n < 3; n++)
        {
            Assert.That((await consumer.Pull()).Kind, Is.EqualTo("feedStopped"));
            await Task.Delay(500);
        }

        await account.PutRight();
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("1000.00"));
    }

    [Test]
    public async Task An_inward_payment_in_another_currency_goes_back_in_it_and_no_other_account_moves()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (_, ofNzd) = await Funded(bank);
        var (account, ofUsd) = await Funded(bank, "USD");
        var (credit, _) = await Arrived(bank, account, ofUsd);

        await Accepted(ofUsd, Return(credit));
        await ofUsd.PullUntil(_ => ofUsd.AcceptedWithNoEntry.Count == 0);

        Assert.That((ofUsd.Entries[^1].Currency, ofUsd.LastPage!.Balance), Is.EqualTo(("USD", "1000.00")));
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

    [Test]
    public async Task What_was_sent_back_does_not_come_back()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var (credit, _) = await Arrived(bank, account, consumer);
        var answer = await Accepted(consumer, Return(credit));
        await bank.SettleAWindow();

        Assert.That(await bank.ComesBack(answer.PaymentId), Is.EqualTo("notAnOutwardPayment"));

        await bank.SettleAWindow();
        await AssertNoMoreThan(3, account, consumer);
        Assert.That(consumer.CameBack, Is.Empty);
    }

    /// <summary>A return instruction for a credit entry, under an instruction id that no other test has.</summary>
    internal static ConsumerReturnInstruction Return(ConsumerEntry credit) => new(Guid.NewGuid().ToString("N"), credit.EntryId);

    /// <summary>The inward payment of the test list arrives: its credit entry, which the consumer has pulled, and its inward payment id.</summary>
    internal static async Task<(ConsumerEntry Credit, string InwardPaymentId)> Arrived(
        BankUnderTest bank, ITestAccount account, ReferenceConsumer consumer, string? reference = "INV 20417")
    {
        var inwardPaymentId = await bank.Inject(account, reference: reference);
        await bank.SettleAWindow();
        var before = Inward().Count;
        await consumer.PullUntil(_ => Inward().Count > before);
        return (Inward()[^1], inwardPaymentId);

        List<ConsumerEntry> Inward() => [.. consumer.Entries.Where(entry => entry is { Direction: "CRDT", ReturnOf: null, Counterparty: not null })];
    }

    /// <summary>The debit entry sends the credit back, whole, and says so.</summary>
    internal static void AssertWentBack(ConsumerEntry debit, ConsumerEntry credit, string reason, string? endToEndId) => Assert.That(
        (debit.Direction, debit.Amount, debit.Currency, debit.Kind, debit.Counterparty, debit.Reference, debit.EndToEndId, debit.ReturnOf, debit.ReturnReason),
        Is.EqualTo(("DBIT", "250.00", credit.Currency, "ordinary", credit.Counterparty, credit.Reference, endToEndId, credit.EntryId, reason)));

    /// <summary>
    /// An account with 100.00, on which an inward payment of 250.00 came and from which a payment of 300.00 went: it holds 50.00,
    /// and not what came.
    /// </summary>
    private static async Task<(ITestAccount Account, ReferenceConsumer Consumer, ConsumerEntry Credit, string InwardPaymentId)> PaidOut(BankUnderTest bank)
    {
        var account = await bank.ServedAccount();
        await account.Credit(100m);
        var consumer = bank.Consumer(account.Number);
        var (credit, inwardPaymentId) = await Arrived(bank, account, consumer);
        await Accepted(consumer, Instruction("300.00"));
        return (account, consumer, credit, inwardPaymentId);
    }

    private static async Task<ConsumerAnswer> Rejected(ReferenceConsumer consumer, ConsumerReturnInstruction instruction, string reason)
    {
        var sent = await consumer.Send(instruction);
        Assert.That((sent.Status, sent.Answer?.Answer, sent.Answer?.RejectionReason), Is.EqualTo((HttpStatusCode.OK, "rejected", reason)), sent.ToString());
        return sent.Answer!;
    }

    /// <summary>The feed has so many entries and no other: a credit that the backend books now is the very next one.</summary>
    private static async Task AssertNoMoreThan(int expected, ITestAccount account, ReferenceConsumer consumer)
    {
        await account.Credit(1m);
        await consumer.PullUntil(_ => consumer.Entries.Any(entry => entry.Amount == "1.00"));
        Assert.That(consumer.Entries, Has.Count.EqualTo(expected + 1));
    }

    private static string Route(ITestAccount account) => $"/v1/accounts/{account.Number}/return-instructions";

    private static async Task<(HttpStatusCode Status, JsonObject Body)> Post(
        BankUnderTest bank, ITestAccount account, byte[] body, string query = "", string contentType = "application/json", string credential = BankUnderTest.First)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route(account) + query) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var response = await bank.Send(credential, request, BankUnderTest.SendReturnInstruction);
        return (response.StatusCode, (JsonObject)JsonNode.Parse(await response.Content.ReadAsStringAsync())!);
    }
}
