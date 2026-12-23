using System.Globalization;
using System.Net;
using System.Text;

namespace MyBank.Contract.Tests;

/// <summary>CH6, Test list, R38 and R39: the reference consumer sends return instructions, and knows an inward payment that went back, against made-up banks.</summary>
public sealed class ReferenceConsumerReturnTests
{
    private const string Account = "99-0001-0000002-000";
    private const string Payer = """, "counterparty": { "name": "Aroha Ngāta", "account": "12-3456-0123456-000" }, "reference": "INV 20417" """;
    private const string Payee = """, "counterparty": { "name": "Harbour Supplies Ltd", "account": "06-0501-0987654-001" }, "reference": "Order 88" """;
    private const string SentBack = """, "returnOf": "e1", "returnReason": "MS02", "endToEndId": "ret-1" """;
    private const string TakenBack = """, "returnOf": "e1", "returnReason": "FOCR" """;
    private const string Accepted = """{ "paymentId": "p1", "answer": "accepted" }""";
    private const string Rejected = """{ "paymentId": "p1", "answer": "rejected", "rejectionReason": "FF12" }""";
    private const string Unavailable = """{ "status": 503, "kind": "unavailable", "title": "Later.", "traceId": "t" }""";

    private static readonly string Inward = Entry("e1", "CRDT", "250.00", Payer);
    private static readonly string ByTheClient = Entry("e2", "DBIT", "250.00", Payer + SentBack);
    private static readonly string ByARecall = Entry("e2", "DBIT", "250.00", Payer + TakenBack);
    private static readonly ConsumerReturnInstruction Return = new("ret-1", "e1");
    private static readonly ConsumerInstruction Payment = new("pay-1", "250.00", "NZD", new ConsumerCounterparty("Harbour Supplies Ltd", "06-0501-0987654-001"), "Order 88");

    // ---- R38: what it sends ----

    [Test]
    public async Task It_sends_the_return_instruction_by_the_description_and_holds_the_answer_with_it()
    {
        var asked = new List<(string Line, string Body)>();
        var consumer = Consumer(asked, Answer(HttpStatusCode.ServiceUnavailable, Unavailable), Ok(Accepted));

        var first = await consumer.Send(Return);
        Assert.That((first.Kind, consumer.AnswerTo("ret-1")), Is.EqualTo(("unavailable", (ConsumerAnswer?)null)));
        await consumer.Send(Return);

        Assert.That(consumer.AnswerTo("ret-1"), Is.EqualTo(new ConsumerAnswer("p1", "accepted", null)));
        Assert.That(asked.Select(one => one.Line), Is.All.EqualTo($"POST /v1/accounts/{Account}/return-instructions application/json"));
        Assert.That(asked[1].Body, Is.EqualTo(asked[0].Body), "the same bytes again");
        Assert.That(ContractSchemas.Real().Validate("ReturnInstruction", asked[0].Body, closed: true), Is.Empty);
        Assert.That(asked[0].Body, Does.Contain("\"ret-1\"").And.Contain("\"e1\""));
    }

    [Test]
    public async Task A_second_answer_with_another_payment_id_is_refused()
    {
        var consumer = Consumer(Ok(Accepted), Ok(Accepted.Replace("p1", "p2", StringComparison.Ordinal)));
        await consumer.Send(Return);

        Assert.That(() => consumer.Send(Return), Throws.TypeOf<AnswerRefusedException>().With.Message.Contains("ret-1"));
        Assert.That(consumer.AnswerTo("ret-1")?.PaymentId, Is.EqualTo("p1"));
    }

    [Test]
    public async Task A_payment_id_that_is_held_for_a_payment_instruction_is_refused()
    {
        var consumer = Consumer(Ok(Accepted), Ok(Accepted));
        await consumer.Send(Payment);

        Assert.That(() => consumer.Send(Return), Throws.TypeOf<AnswerRefusedException>().With.Message.Contains("pay-1"));
    }

    [Test]
    public async Task An_answer_to_a_return_instruction_whose_id_is_held_for_another_instruction_is_refused()
    {
        var consumer = Consumer(Ok(Accepted), Ok(Accepted), Ok(Accepted));
        await consumer.Send(Payment);

        Assert.That(() => consumer.Send(new ConsumerReturnInstruction("pay-1", "e1")), Throws.TypeOf<AnswerRefusedException>());
        Assert.That(() => consumer.Send(new ConsumerReturnInstruction("pay-1", "e2")), Throws.TypeOf<AnswerRefusedException>());
    }

    [Test]
    public async Task A_reason_of_a_rejection_that_it_does_not_know_is_taken()
    {
        var consumer = Consumer(Ok(Rejected.Replace("FF12", "ZZ99", StringComparison.Ordinal)));

        await consumer.Send(Return);

        Assert.That(consumer.AnswerTo("ret-1")?.RejectionReason, Is.EqualTo("ZZ99"));
    }

    // ---- R39: what it knows ----

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(false, false)]
    public async Task It_takes_an_inward_payment_and_the_debit_that_sends_it_back_and_names_it(bool byTheClient, bool inOnePage)
    {
        var debit = byTheClient ? ByTheClient : ByARecall;
        var pages = inOnePage ? new[] { Page(0m, Inward, debit) } : [Page(250m, Inward), Page(0m, debit)];
        var consumer = Consumer([Ok(Accepted), .. pages]);
        await consumer.Send(Return);

        foreach (var _ in pages)
        {
            Assert.That(consumer.WentBack, Is.Empty);
            Assert.That(() => consumer.Pull(), Throws.Nothing);
        }

        Assert.That(consumer.WentBack, Is.EquivalentTo(new Dictionary<string, (string, string?)> { ["e1"] = byTheClient ? ("MS02", "ret-1") : ("FOCR", null) }));
        Assert.That(consumer.AcceptedWithNoEntry, Is.EqualTo(byTheClient ? [] : new[] { "ret-1" }));
        Assert.That(consumer.CameBack, Is.Empty);
    }

    [Test]
    public async Task It_takes_the_debit_of_a_return_instruction_that_has_no_answer_yet()
    {
        var consumer = Consumer(Answer(HttpStatusCode.ServiceUnavailable, Unavailable), Page(0m, Inward, ByTheClient), Ok(Rejected), Ok(Accepted));
        await consumer.Send(Return);

        Assert.That(() => consumer.Pull(), Throws.Nothing);

        Assert.That(() => consumer.Send(Return), Throws.TypeOf<AnswerRefusedException>().With.Message.Contains("e2"), "a rejection, when an entry carries its id");
        Assert.That((await consumer.Send(Return)).Answer?.Answer, Is.EqualTo("accepted"));
    }

    [Test]
    public void It_takes_a_return_reason_that_it_does_not_know()
    {
        var consumer = Reader(Page(0m, Inward, ByARecall.Replace("FOCR", "ZZ99", StringComparison.Ordinal)));

        Assert.That(() => consumer.Pull(), Throws.Nothing);

        Assert.That(consumer.WentBack.Values, Is.EqualTo(new[] { ("ZZ99", (string?)null) }));
    }

    [Test]
    public void It_takes_an_entry_that_the_bank_took_back_after_the_inward_payment_went_back()
    {
        var consumer = Reader(Page(-250m, Inward, ByARecall, Entry("e3", "DBIT", "250.00", """, "returnOf": "e1" """)));

        Assert.That(() => consumer.Pull(), Throws.Nothing);

        Assert.That(consumer.Entries, Has.Count.EqualTo(3));
        Assert.That(consumer.WentBack, Has.Count.EqualTo(1));
    }

    private static IEnumerable<TestCaseData> Refusals()
    {
        const string debitOfAPayment = Payee + """, "endToEndId": "pay-1" """;
        const string cameBack = debitOfAPayment + """, "returnOf": "p1", "returnReason": "AC04" """;
        yield return Case("a debit that returns a debit", "e2", Entry("p1", "DBIT", "250.00", debitOfAPayment), ByARecall.Replace("e1", "p1", StringComparison.Ordinal));
        yield return Case(
            "a debit that returns a payment that came back", NotOfAnInwardPayment,
            Entry("p1", "DBIT", "250.00", debitOfAPayment), Entry("p2", "CRDT", "250.00", cameBack), Entry("e2", "DBIT", "250.00", Payee + TakenBack.Replace("e1", "p2", StringComparison.Ordinal)));
        yield return Case(
            "a debit that returns a credit with no counterparty", NotOfAnInwardPayment,
            Entry("p1", "CRDT", "250.00"), Entry("e2", "DBIT", "250.00", TakenBack.Replace("e1", "p1", StringComparison.Ordinal)));
        yield return Case("another amount", SaysSomethingElse, Inward, ByARecall.Replace("250.00", "249.99", StringComparison.Ordinal));
        yield return Case("another account of the counterparty", SaysSomethingElse, Inward, ByARecall.Replace("0123456-000", "0123456-001", StringComparison.Ordinal));
        yield return Case("no reference", SaysSomethingElse, Inward, ByARecall.Replace(""", "reference": "INV 20417" """, "", StringComparison.Ordinal));
        yield return Case("an inward payment that goes back twice", Already, Inward, ByARecall, ByARecall.Replace("\"e2\"", "\"e3\"", StringComparison.Ordinal));
        yield return Case(
            "two debits with one end-to-end id", "and so does e2",
            Inward, ByTheClient, Entry("e3", "CRDT", "250.00", Payer), ByTheClient.Replace("\"e2\"", "\"e4\"", StringComparison.Ordinal).Replace("\"e1\"", "\"e3\"", StringComparison.Ordinal));
        yield return Case(
            "a credit that returns the debit by which an inward payment went back", "is no credit that returns the debit of a payment",
            Inward, ByTheClient, Entry("e3", "CRDT", "250.00", Payer + SentBack.Replace("e1", "e2", StringComparison.Ordinal)));

        static TestCaseData Case(string name, string says, params string[] entries) => new TestCaseData(says, entries).SetName($"A page is refused: {name}");
    }

    private const string NotOfAnInwardPayment = "is no debit that returns the credit of an inward payment";
    private const string SaysSomethingElse = "and says something else";
    private const string Already = "has gone back already";

    [TestCaseSource(nameof(Refusals))]
    public void A_page_that_breaks_a_rule_of_an_inward_payment_that_went_back_is_refused_and_nothing_of_it_is_held(string says, string[] entries)
    {
        var consumer = Reader(Page(entries.Sum(Signed), entries));

        Assert.That(() => consumer.Pull(), Throws.TypeOf<PageRefusedException>().With.Message.Contains(says));
        Assert.That(consumer.Entries, Is.Empty);
    }

    private static IEnumerable<TestCaseData> OtherInstructions()
    {
        yield return Case("one that was never sent", Return with { InstructionId = "ret-2" }, Accepted, "which was never sent");
        yield return Case("one that was rejected", Return, Rejected, "which was rejected");
        yield return Case("one for another entry", Return with { ReturnOf = "e0" }, Accepted, "returns something else");
        yield return Case("a payment instruction", Payment with { InstructionId = "ret-1" }, Accepted, "says something else");

        static TestCaseData Case(string name, ConsumerSending sent, string answer, string says) =>
            new TestCaseData(sent, answer, says).SetName($"A debit that sends an inward payment back is refused: {name}");
    }

    [TestCaseSource(nameof(OtherInstructions))]
    public async Task A_debit_that_does_not_go_with_its_return_instruction_is_refused(ConsumerSending sent, string answer, string says)
    {
        var consumer = Consumer(Ok(answer), Page(0m, Inward, ByTheClient));
        await consumer.Send(sent);

        Assert.That(() => consumer.Pull(), Throws.TypeOf<PageRefusedException>().With.Message.Contains("e2").And.Message.Contains(says));
        Assert.That(consumer.Entries, Is.Empty);
    }

    [Test]
    public async Task The_debit_of_a_payment_that_carries_the_id_of_a_return_instruction_is_refused()
    {
        var consumer = Consumer(Ok(Accepted), Page(-250m, Entry("e2", "DBIT", "250.00", Payer + """, "endToEndId": "ret-1" """)));
        await consumer.Send(Return);

        Assert.That(() => consumer.Pull(), Throws.TypeOf<PageRefusedException>().With.Message.Contains("e2"));
    }

    private static decimal Signed(string entry)
    {
        using var json = System.Text.Json.JsonDocument.Parse(entry);
        var amount = decimal.Parse(json.RootElement.GetProperty("amount").GetProperty("amount").GetString()!, CultureInfo.InvariantCulture);
        return json.RootElement.GetProperty("direction").GetString() == "CRDT" ? amount : -amount;
    }

    private static string Entry(string id, string direction, string amount, string more = "") =>
        $$"""
        { "entryId": "{{id}}", "direction": "{{direction}}", "amount": { "amount": "{{amount}}", "currency": "NZD" },
          "bookingDate": "2026-12-05", "valueDate": "2026-12-05", "kind": "ordinary"{{more}} }
        """;

    /// <summary>A page whose cursor is drawn, with the balance after its entries.</summary>
    private static Func<HttpResponseMessage> Page(decimal balance, params string[] entries) => Ok(
        $$"""
        { "entries": [ {{string.Join(", ", entries)}} ], "cursor": "{{Guid.NewGuid():N}}", "hasMore": false,
          "statementBalance": { "amount": "{{balance.ToString("0.00", CultureInfo.InvariantCulture)}}", "currency": "NZD" } }
        """);

    private static Func<HttpResponseMessage> Ok(string body) => Answer(HttpStatusCode.OK, body);

    private static Func<HttpResponseMessage> Answer(HttpStatusCode status, string body) =>
        () => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>One that only reads: it holds an entry to the rules that need no instruction (R40).</summary>
    private static ReferenceConsumer Reader(params Func<HttpResponseMessage>[] answers) => Consumer([], onlyReads: true, answers);

    private static ReferenceConsumer Consumer(params Func<HttpResponseMessage>[] answers) => Consumer([], onlyReads: false, answers);

    private static ReferenceConsumer Consumer(List<(string Line, string Body)> asked, params Func<HttpResponseMessage>[] answers) => Consumer(asked, onlyReads: false, answers);

    /// <summary>A consumer of a bank that gives the answers, one after the other. What the bank was asked is added to the list.</summary>
    private static ReferenceConsumer Consumer(List<(string Line, string Body)> asked, bool onlyReads, Func<HttpResponseMessage>[] answers)
    {
        var next = 0;
        return new ReferenceConsumer(Reply, Account, "a-secret", new RunIds(), onlyReads);

        async Task<HttpResponseMessage> Reply(HttpRequestMessage request)
        {
            asked.Add((
                $"{request.Method} {request.RequestUri!.OriginalString} {request.Content?.Headers.ContentType}".TrimEnd(),
                request.Content is null ? "" : await request.Content.ReadAsStringAsync()));
            return answers[next++]();
        }
    }
}
