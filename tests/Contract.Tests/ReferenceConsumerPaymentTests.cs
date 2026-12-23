using System.Net;
using System.Text;

namespace MyBank.Contract.Tests;

/// <summary>CH4, Test list, R53 and R54: the reference consumer sends instructions, against made-up banks.</summary>
public sealed class ReferenceConsumerPaymentTests
{
    private const string Account = "99-0001-0000002-000";
    private const string PaymentId = "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37";
    private const string AcceptedAnswer = $$"""{ "paymentId": "{{PaymentId}}", "answer": "accepted" }""";
    private const string RejectedAnswer = $$"""{ "paymentId": "{{PaymentId}}", "answer": "rejected", "rejectionReason": "AM04" }""";
    private const string Unavailable = """{ "status": 503, "kind": "unavailable", "title": "Later.", "traceId": "t" }""";

    private static readonly ConsumerInstruction Instruction =
        new("pay-1", "600.00", "NZD", new ConsumerCounterparty("Harbour Supplies Ltd", "06-0501-0987654-001"), "Order 88");

    [Test]
    public async Task It_sends_the_instruction_by_the_description_and_holds_the_answer_with_it()
    {
        var bank = new Bank(Ok(AcceptedAnswer), Ok("""{ "paymentId": "p2", "answer": "accepted" }"""));
        var consumer = bank.Consumer();

        var sent = await consumer.Send(Instruction);
        await consumer.Send(Instruction with { InstructionId = "pay-2", Reference = null }, Encoding.UTF8.GetBytes("{}"));

        Assert.That(sent.Answer, Is.EqualTo(new ConsumerAnswer(PaymentId, "accepted", null)));
        Assert.That(consumer.AnswerTo("pay-1"), Is.EqualTo(sent.Answer));
        Assert.That(bank.Asked[0].Line, Is.EqualTo($"POST /v1/accounts/{Account}/payment-instructions application/json"));
        Assert.That(ContractSchemas.Real().Validate("PaymentInstruction", bank.Asked[0].Body, closed: true), Is.Empty);
        Assert.That(ContractSchemas.Real().Validate("PaymentInstruction", Encoding.UTF8.GetString((Instruction with { Reference = null }).Body()), closed: true), Is.Empty);
        Assert.That(bank.Asked[1].Body, Is.EqualTo("{}"), "the body that the test gave");
    }

    [Test]
    public async Task After_an_error_and_after_a_response_with_no_body_it_holds_no_answer_and_sends_the_same_bytes_again()
    {
        var bank = new Bank(
            Answer(HttpStatusCode.ServiceUnavailable, Unavailable),
            Answer(HttpStatusCode.OK, ""),
            () => throw new HttpRequestException("no connection"),
            Ok(AcceptedAnswer));
        var consumer = bank.Consumer();

        var got = new List<(HttpStatusCode?, string?, ConsumerAnswer?)>();
        for (var n = 0; n < 3; n++)
        {
            var sent = await consumer.Send(Instruction);
            got.Add((sent.Status, sent.Kind, sent.Answer));
            Assert.That(consumer.AnswerTo("pay-1"), Is.Null);
        }

        await consumer.Send(Instruction);

        Assert.That(got, Is.EqualTo(new (HttpStatusCode?, string?, ConsumerAnswer?)[]
        {
            (HttpStatusCode.ServiceUnavailable, "unavailable", null), (HttpStatusCode.OK, null, null), (null, null, null),
        }));
        Assert.That(bank.Asked.Select(asked => asked.Body).Distinct().Count(), Is.EqualTo(1));
        Assert.That(consumer.AnswerTo("pay-1"), Is.Not.Null);
    }

    private static IEnumerable<TestCaseData> SecondAnswers()
    {
        yield return Case("another payment id", AcceptedAnswer, AcceptedAnswer.Replace("9d2f", "0000", StringComparison.Ordinal));
        yield return Case("rejected after accepted", AcceptedAnswer, RejectedAnswer);
        yield return Case("another reason", RejectedAnswer, RejectedAnswer.Replace("AM04", "AC04", StringComparison.Ordinal));

        static TestCaseData Case(string name, string first, string second) => new TestCaseData(first, second).SetName($"A second answer is refused: {name}");
    }

    [TestCaseSource(nameof(SecondAnswers))]
    public async Task A_second_answer_that_differs_is_refused_and_the_first_is_held(string first, string second)
    {
        var consumer = new Bank(Ok(first), Ok(first), Ok(second)).Consumer();
        await consumer.Send(Instruction);
        var held = consumer.AnswerTo("pay-1");
        await consumer.Send(Instruction with { Amount = "600.0000" });

        Assert.That(() => consumer.Send(Instruction), Throws.TypeOf<AnswerRefusedException>().With.Message.Contains("pay-1").And.Message.Contains(Account));
        Assert.That(consumer.AnswerTo("pay-1"), Is.EqualTo(held));
    }

    [TestCase("""{ "paymentId": "p1", "answer": "rejected" }""")]
    [TestCase("""{ "paymentId": "p1", "answer": "accepted", "rejectionReason": "AM04" }""")]
    [TestCase("""{ "paymentId": "p1", "answer": "pending" }""")]
    public void An_answer_that_says_too_little_or_too_much_is_refused(string answer)
    {
        var consumer = new Bank(Ok(answer)).Consumer();

        Assert.That(() => consumer.Send(Instruction), Throws.TypeOf<AnswerRefusedException>());
        Assert.That(consumer.AnswerTo("pay-1"), Is.Null);
    }

    [Test]
    public async Task An_answer_to_an_instruction_whose_id_is_held_for_another_is_refused()
    {
        var consumer = new Bank(Ok(AcceptedAnswer), Ok(AcceptedAnswer)).Consumer();
        await consumer.Send(Instruction);

        Assert.That(() => consumer.Send(Instruction with { Amount = "600.01" }), Throws.TypeOf<AnswerRefusedException>().With.Message.Contains("600.01"));
    }

    [Test]
    public async Task A_payment_id_that_is_held_for_another_instruction_of_the_run_is_refused()
    {
        var ids = new RunIds();
        await new Bank(Ok(AcceptedAnswer)).Consumer(ids, "99-0001-0000003-000").Send(Instruction);
        var consumer = new Bank(Ok(AcceptedAnswer), Ok(AcceptedAnswer.Replace("9d2f", "0000", StringComparison.Ordinal)), Ok(AcceptedAnswer.Replace("9d2f", "0000", StringComparison.Ordinal))).Consumer(ids);

        Assert.That(() => consumer.Send(Instruction), Throws.TypeOf<AnswerRefusedException>().With.Message.Contains("99-0001-0000003-000"));
        await consumer.Send(Instruction);
        Assert.That(() => consumer.Send(Instruction with { InstructionId = "pay-2" }), Throws.TypeOf<AnswerRefusedException>().With.Message.Contains("pay-1"));
    }

    [Test]
    public async Task An_answer_with_a_field_and_a_reason_that_it_does_not_know_is_taken()
    {
        var consumer = new Bank(Ok("""{ "paymentId": "p1", "answer": "rejected", "rejectionReason": "ZZ99", "note": { "any": [1] } }""")).Consumer();

        await consumer.Send(Instruction);

        Assert.That(consumer.AnswerTo("pay-1"), Is.EqualTo(new ConsumerAnswer("p1", "rejected", "ZZ99")));
    }

    [Test]
    public async Task It_names_the_accepted_instructions_that_have_no_entry_yet()
    {
        var consumer = new Bank(
            Ok(AcceptedAnswer), Ok("""{ "paymentId": "p2", "answer": "rejected", "rejectionReason": "AM04" }"""), Ok("""{ "paymentId": "p3", "answer": "accepted" }"""),
            Page(400m, Debit("e1", "pay-1"))).Consumer();
        await consumer.Send(Instruction);
        await consumer.Send(Instruction with { InstructionId = "pay-2" });
        await consumer.Send(Instruction with { InstructionId = "pay-3" });
        Assert.That(consumer.AcceptedWithNoEntry, Is.EqualTo(new[] { "pay-1", "pay-3" }));

        await consumer.Pull();

        Assert.That(consumer.AcceptedWithNoEntry, Is.EqualTo(new[] { "pay-3" }));
    }

    private static IEnumerable<TestCaseData> OtherEntries()
    {
        yield return Case("an instruction that was rejected", RejectedAnswer, Debit("e1", "pay-1"));
        yield return Case("an instruction that was never sent", AcceptedAnswer, Debit("e1", "pay-9"));
        yield return Case("another amount", AcceptedAnswer, Debit("e1", "pay-1", amount: "600.01"));
        yield return Case("another account of the payee", AcceptedAnswer, Debit("e1", "pay-1", payee: "06-0501-0987654-002"));
        yield return Case("another reference", AcceptedAnswer, Debit("e1", "pay-1", reference: "Order 89"));
        yield return Case("two entries in one page", AcceptedAnswer, Debit("e1", "pay-1"), Debit("e2", "pay-1"));

        static TestCaseData Case(string name, string answer, params string[] entries) => new TestCaseData(answer, entries).SetName($"An entry of a payment is refused: {name}");
    }

    [TestCaseSource(nameof(OtherEntries))]
    public async Task An_entry_that_does_not_go_with_the_instructions_is_refused_and_nothing_is_held(string answer, string[] entries)
    {
        var consumer = new Bank(Ok(answer), Page(0m, entries)).Consumer();
        await consumer.Send(Instruction);

        Assert.That(() => consumer.Pull(), Throws.TypeOf<PageRefusedException>().With.Message.Contains("e1"));
        Assert.That(consumer.Entries, Is.Empty);
    }

    [Test]
    public async Task A_second_entry_of_a_payment_in_a_later_page_is_refused_and_one_that_returns_it_is_taken()
    {
        var consumer = new Bank(
            Ok(AcceptedAnswer), Page(400m, Debit("e1", "pay-1")), Page(1000m, Debit("e2", "pay-1").Replace("DBIT", "CRDT", StringComparison.Ordinal).Replace("\"kind\"", "\"returnOf\": \"e1\", \"kind\"", StringComparison.Ordinal)),
            Page(400m, Debit("e3", "pay-1"))).Consumer();
        await consumer.Send(Instruction);
        await consumer.Pull();
        await consumer.Pull();

        Assert.That(() => consumer.Pull(), Throws.TypeOf<PageRefusedException>().With.Message.Contains("e3").And.Message.Contains("e1"));
        Assert.That(consumer.Entries, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task An_entry_of_an_instruction_with_no_answer_yet_is_taken_and_a_rejection_after_it_is_refused()
    {
        var consumer = new Bank(Answer(HttpStatusCode.ServiceUnavailable, Unavailable), Page(400m, Debit("e1", "pay-1")), Ok(RejectedAnswer), Ok(AcceptedAnswer)).Consumer();
        await consumer.Send(Instruction);
        await consumer.Pull();
        Assert.That(consumer.Entries, Has.Count.EqualTo(1));

        Assert.That(() => consumer.Send(Instruction), Throws.TypeOf<AnswerRefusedException>().With.Message.Contains("e1"));
        Assert.That((await consumer.Send(Instruction)).Answer?.Answer, Is.EqualTo("accepted"));
    }

    [Test]
    public async Task An_instruction_that_the_bank_refused_with_a_status_of_4xx_was_not_taken()
    {
        var consumer = new Bank(
            Answer(HttpStatusCode.BadRequest, """{ "status": 400, "kind": "invalidRequest", "title": "No.", "traceId": "t" }"""), Page(400m, Debit("e1", "pay-1"))).Consumer();
        Assert.That((await consumer.Send(Instruction)).Kind, Is.EqualTo("invalidRequest"));

        Assert.That(() => consumer.Pull(), Throws.TypeOf<PageRefusedException>().With.Message.Contains("pay-1"));
    }

    [Test]
    public async Task One_that_only_reads_takes_the_entries_of_instructions_it_did_not_send_and_not_two_of_one()
    {
        var consumer = new Bank(Page(400m, Debit("e1", "pay-1")), Page(-200m, Debit("e2", "pay-1"))).Consumer(onlyReads: true);
        await consumer.Pull();
        Assert.That(consumer.Entries, Has.Count.EqualTo(1));

        Assert.That(() => consumer.Pull(), Throws.TypeOf<PageRefusedException>().With.Message.Contains("pay-1"));
    }

    private static string Debit(string id, string endToEndId, string amount = "600.00", string payee = "06-0501-0987654-001", string reference = "Order 88") =>
        $$"""
        { "entryId": "{{id}}", "direction": "DBIT", "amount": { "amount": "{{amount}}", "currency": "NZD" }, "bookingDate": "2026-12-05", "valueDate": "2026-12-05",
          "kind": "ordinary", "endToEndId": "{{endToEndId}}", "counterparty": { "name": "Harbour Supplies Ltd", "account": "{{payee}}" }, "reference": "{{reference}}" }
        """;

    /// <summary>A page whose cursor is drawn, with the balance after its entries.</summary>
    private static Func<HttpResponseMessage> Page(decimal balance, params string[] entries) => Ok(
        $$"""
        { "entries": [ {{string.Join(", ", entries)}} ], "cursor": "{{Guid.NewGuid():N}}", "hasMore": false,
          "statementBalance": { "amount": "{{balance.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}}", "currency": "NZD" } }
        """);

    private static Func<HttpResponseMessage> Ok(string body) => Answer(HttpStatusCode.OK, body);

    private static Func<HttpResponseMessage> Answer(HttpStatusCode status, string body) =>
        () => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>A bank that gives the answers of the test, one after the other, and keeps what it was asked.</summary>
    private sealed class Bank(params Func<HttpResponseMessage>[] answers)
    {
        private int _next;

        public List<(string Line, string Body)> Asked { get; } = [];

        public ReferenceConsumer Consumer(RunIds? ids = null, string account = Account, bool onlyReads = false) => new(Reply, account, "a-secret", ids ?? new RunIds(), onlyReads);

        private async Task<HttpResponseMessage> Reply(HttpRequestMessage request)
        {
            Asked.Add((
                $"{request.Method} {request.RequestUri!.OriginalString} {request.Content?.Headers.ContentType}".TrimEnd(),
                request.Content is null ? "" : await request.Content.ReadAsStringAsync()));
            return answers[_next++]();
        }
    }
}
