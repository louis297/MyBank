using System.Globalization;
using System.Net;
using System.Text;

namespace MyBank.Contract.Tests;

/// <summary>CH5, Test list, R36: the reference consumer knows an inward payment and a payment that came back, against made-up banks.</summary>
public sealed class ReferenceConsumerClearingTests
{
    private const string Account = "99-0001-0000002-000";
    private const string Payee = """, "counterparty": { "name": "Harbour Supplies Ltd", "account": "06-0501-0987654-001" }""";
    private const string OfThePayment = $$""", "endToEndId": "pay-1"{{Payee}}, "reference": "Order 88" """;
    private const string Back = """, "returnOf": "e1", "returnReason": "AC04" """;

    private static readonly string Payment = Entry("e1", "DBIT", "600.00", OfThePayment);
    private static readonly string Returned = Entry("e2", "CRDT", "600.00", OfThePayment + Back);

    [Test]
    public async Task It_takes_an_inward_payment()
    {
        var consumer = Consumer(Page(250m, Entry("e1", "CRDT", "250.00", """, "counterparty": { "name": "Aroha Ngāta", "account": "12-3456-0123456-000" }, "reference": "INV 20417" """)));

        await consumer.Pull();

        Assert.That(consumer.Entries.Single().Counterparty, Is.EqualTo(new ConsumerCounterparty("Aroha Ngāta", "12-3456-0123456-000")));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task It_takes_a_payment_and_the_credit_that_sends_it_back(bool inOnePage)
    {
        var consumer = inOnePage ? Consumer(Page(0m, Payment, Returned)) : Consumer(Page(-600m, Payment), Page(0m, Returned));

        await consumer.Pull();
        if (!inOnePage)
        {
            await consumer.Pull();
        }

        Assert.That(consumer.Entries.Select(entry => entry.ReturnReason), Is.EqualTo(new[] { null, "AC04" }));
    }

    private static IEnumerable<TestCaseData> Refusals()
    {
        yield return Case("a reason on an entry that returns nothing", Entry("e2", "CRDT", "600.00", """, "returnReason": "AC04" """));
        yield return Case("a credit that returns nothing with an end-to-end id", Entry("e2", "CRDT", "600.00", OfThePayment.Replace("pay-1", "pay-2", StringComparison.Ordinal)));
        yield return Case("a reason on a debit", Entry("e0", "CRDT", "600.00"), Entry("e2", "DBIT", "600.00", """, "returnOf": "e0", "returnReason": "AC04" """));
        yield return Case("a reason on the return of a debit with no end-to-end id", Entry("e0", "DBIT", "600.00"), Entry("e2", "CRDT", "600.00", """, "returnOf": "e0", "returnReason": "AC04" """));
        yield return Case("another amount", Entry("e2", "CRDT", "599.99", OfThePayment + Back));
        yield return Case("another end-to-end id", Returned.Replace("pay-1", "pay-2", StringComparison.Ordinal));
        yield return Case("another account of the counterparty", Returned.Replace("0987654-001", "0987654-002", StringComparison.Ordinal));
        yield return Case("no reference", Returned.Replace(""", "reference": "Order 88" """, "", StringComparison.Ordinal));
        yield return Case("a payment that comes back twice", Returned, Returned.Replace("\"e2\"", "\"e3\"", StringComparison.Ordinal));

        static TestCaseData Case(string name, params string[] entries) => new TestCaseData((object)entries).SetName($"A page is refused: {name}");
    }

    [TestCaseSource(nameof(Refusals))]
    public async Task A_page_that_breaks_a_rule_of_the_two_sorts_of_entry_is_refused_and_nothing_of_it_is_held(string[] entries)
    {
        var balance = -600m + entries.Sum(Signed);
        var consumer = Consumer(Page(-600m, Payment), Page(balance, entries));
        await consumer.Pull();

        Assert.That(() => consumer.Pull(), Throws.TypeOf<PageRefusedException>().With.Message.Contains(entries.Length == 1 || entries[0] != Returned ? "e2" : "e3"));
        Assert.That(consumer.Entries, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task It_takes_an_entry_that_the_bank_took_back_after_the_payment_came_back()
    {
        var consumer = Consumer(Page(0m, Payment, Returned), Page(600m, Entry("e3", "CRDT", "600.00", """, "returnOf": "e1" """)));
        await consumer.Pull();

        await consumer.Pull();

        Assert.That(consumer.Entries, Has.Count.EqualTo(3));
    }

    [Test]
    public async Task It_names_the_instructions_that_have_come_back_each_with_its_reason_also_one_it_does_not_know()
    {
        var consumer = Consumer(
            onlyReads: false,
            Ok("""{ "paymentId": "p1", "answer": "accepted" }"""), Ok("""{ "paymentId": "p2", "answer": "accepted" }"""),
            Page(-1200m, Payment, Payment.Replace("\"e1\"", "\"e4\"", StringComparison.Ordinal).Replace("pay-1", "pay-2", StringComparison.Ordinal)),
            Page(-600m, Returned.Replace("AC04", "ZZ99", StringComparison.Ordinal)));
        var instruction = new ConsumerInstruction("pay-1", "600.00", "NZD", new ConsumerCounterparty("Harbour Supplies Ltd", "06-0501-0987654-001"), "Order 88");
        await consumer.Send(instruction);
        await consumer.Send(instruction with { InstructionId = "pay-2" });
        await consumer.Pull();
        Assert.That(consumer.CameBack, Is.Empty);

        await consumer.Pull();

        Assert.That(consumer.CameBack, Is.EquivalentTo(new Dictionary<string, string> { ["pay-1"] = "ZZ99" }));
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

    private static Func<HttpResponseMessage> Ok(string body) =>
        () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>One that only reads: none of the rules of R36 needs an instruction (R37).</summary>
    private static ReferenceConsumer Consumer(params Func<HttpResponseMessage>[] answers) => Consumer(onlyReads: true, answers);

    private static ReferenceConsumer Consumer(bool onlyReads, params Func<HttpResponseMessage>[] answers)
    {
        var next = 0;
        return new ReferenceConsumer(_ => Task.FromResult(answers[next++]()), Account, "a-secret", new RunIds(), onlyReads);
    }
}
