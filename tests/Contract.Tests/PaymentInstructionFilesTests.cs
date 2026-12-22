namespace MyBank.Contract.Tests;

/// <summary>CH4, Test list, R1 and R6: what the contract's files say of a payment instruction, with no bank.</summary>
public sealed class PaymentInstructionFilesTests
{
    private const string Instruction =
        """
        { "instructionId": "pay-1", "amount": { "amount": "600.00", "currency": "NZD" },
          "payee": { "name": "Harbour Supplies Ltd", "account": "06-0501-0987654-001" }, "reference": "Order 88" }
        """;

    private const string Accepted = """{ "paymentId": "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37", "answer": "accepted" }""";
    private const string Rejected = """{ "paymentId": "c07e5a9134bd4f6282d1e9f0a3b56c48", "answer": "rejected", "rejectionReason": "AM04" }""";

    private static readonly string Root = RepositoryRoot.Find();
    private static readonly ContractSchemas Schemas = ContractSchemas.Real();

    [Test]
    public void The_description_has_the_operation_send_payment_instruction()
    {
        var operations = Operation.All(Description.Read(Root, ContractPaths.Description(1)).Json!);

        Assert.That(
            operations.Select(operation => (operation.OperationId, operation.Place, operation.BodySchema, operation.ResultSchema)),
            Has.One.EqualTo(("sendPaymentInstruction", "POST /v1/accounts/{accountNumber}/payment-instructions", "PaymentInstruction", "PaymentAnswer")));
    }

    [TestCase("request", "PaymentInstruction")]
    [TestCase("response", "PaymentAnswer")]
    public void Each_example_is_valid_in_the_closed_reading(string of, string schema)
    {
        var examples = Directory.GetFiles(Path.Combine(Root, ContractPaths.Examples(1), "sendPaymentInstruction"), $"*.{of}.json");

        Assert.That(examples, Is.Not.Empty);
        foreach (var example in examples)
        {
            Assert.That(Schemas.Validate(schema, File.ReadAllText(example), closed: true), Is.Empty, Path.GetFileName(example));
        }
    }

    [Test]
    public void An_instruction_is_taken_with_a_reference_and_without_one()
    {
        Assert.That(Schemas.Validate("PaymentInstruction", Instruction, closed: true), Is.Empty);
        Assert.That(Schemas.Validate("PaymentInstruction", Changed(", \"reference\": \"Order 88\"", ""), closed: true), Is.Empty);
    }

    private static IEnumerable<TestCaseData> OtherInstructions()
    {
        yield return Case("no instructionId", "\"instructionId\": \"pay-1\", ", "");
        yield return Case("no amount", "\"amount\": { \"amount\": \"600.00\", \"currency\": \"NZD\" },", "");
        yield return Case("no payee", "\"payee\": { \"name\": \"Harbour Supplies Ltd\", \"account\": \"06-0501-0987654-001\" }, ", "");
        yield return Case("an instructionId of 36 characters", "pay-1", new string('a', 36));
        yield return Case("an amount that is a number", "\"600.00\"", "600.00");
        yield return Case("a payee without account", ", \"account\": \"06-0501-0987654-001\"", "");
        yield return Case("a payee.name of 141 characters", "Harbour Supplies Ltd", new string('a', 141));
        yield return Case("a payee.account of 35 characters", "06-0501-0987654-001", new string('1', 35));
        yield return Case("an empty reference", "Order 88", "");
        yield return Case("a field executionDate", "\"reference\"", "\"executionDate\": \"2026-12-22\", \"reference\"");

        static TestCaseData Case(string name, string old, string changed) => new TestCaseData(old, changed).SetName($"PaymentInstruction refuses {name}");
    }

    [TestCaseSource(nameof(OtherInstructions))]
    public void Another_instruction_is_refused(string old, string changed) =>
        Assert.That(Schemas.Validate("PaymentInstruction", Changed(old, changed)), Is.Not.Empty);

    [TestCase(Accepted)]
    [TestCase(Rejected)]
    public void Both_answers_are_taken(string answer) => Assert.That(Schemas.Validate("PaymentAnswer", answer, closed: true), Is.Empty);

    [TestCase("\"paymentId\": \"c07e5a9134bd4f6282d1e9f0a3b56c48\", ", "")]
    [TestCase("\"rejected\"", "\"pending\"")]
    [TestCase("AM04", "AM040")]
    public void Another_answer_is_refused(string old, string changed)
    {
        var answer = Rejected.Replace(old, changed, StringComparison.Ordinal);
        Assert.That(answer, Is.Not.EqualTo(Rejected), "nothing was changed");
        Assert.That(Schemas.Validate("PaymentAnswer", answer), Is.Not.Empty);
    }

    [Test]
    public void An_answer_with_a_field_of_a_later_version_is_taken_and_the_closed_reading_refuses_it()
    {
        var answer = Accepted.Replace(" }", ", \"note\": \"new\" }", StringComparison.Ordinal);

        Assert.That(Schemas.Validate("PaymentAnswer", answer), Is.Empty);
        Assert.That(Schemas.Validate("PaymentAnswer", answer, closed: true), Is.Not.Empty);
    }

    private static string Changed(string old, string changed)
    {
        var instruction = Instruction.Replace(old, changed, StringComparison.Ordinal);
        Assert.That(instruction, Is.Not.EqualTo(Instruction), "nothing was changed");
        return instruction;
    }
}
