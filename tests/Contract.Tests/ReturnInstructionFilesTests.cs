using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>CH6, Test list, R1 and R7: what the contract's files say of a return instruction and of an inward payment that went back, with no bank.</summary>
public sealed class ReturnInstructionFilesTests
{
    private const string Instruction = """{ "instructionId": "7b1d4e9c2a5f4d3e8c6b0a1f9e2d3c4b", "returnOf": "1678360789cf84139e88815b3e10fd19" }""";

    private static readonly string Root = RepositoryRoot.Find();
    private static readonly ContractSchemas Schemas = ContractSchemas.Real();

    [Test]
    public void The_description_has_the_operation_send_return_instruction_beside_the_two_before_it()
    {
        var operations = Operation.All(Description.Read(Root, ContractPaths.Description(1)).Json!);

        Assert.That(
            operations.Select(operation => (operation.OperationId, operation.Place, operation.BodySchema, operation.ResultSchema)),
            Has.One.EqualTo(("sendReturnInstruction", "POST /v1/accounts/{accountNumber}/return-instructions", "ReturnInstruction", "PaymentAnswer")));
        Assert.That(operations.Select(operation => operation.OperationId), Is.SupersetOf(new[] { "listEntries", "sendPaymentInstruction" }));
    }

    [TestCase("request", "ReturnInstruction")]
    [TestCase("response", "PaymentAnswer")]
    public void Each_example_is_valid_in_the_closed_reading(string of, string schema)
    {
        var examples = Directory.GetFiles(Path.Combine(Root, ContractPaths.Examples(1), "sendReturnInstruction"), $"*.{of}.json");

        Assert.That(examples, Is.Not.Empty);
        foreach (var example in examples)
        {
            Assert.That(Schemas.Validate(schema, File.ReadAllText(example), closed: true), Is.Empty, Path.GetFileName(example));
        }
    }

    [Test]
    public void The_example_of_inward_payments_that_went_back_says_what_their_credits_say()
    {
        var page = File.ReadAllText(Path.Combine(Root, ContractPaths.Examples(1), "listEntries", "inwardPaymentsSentBack.response.json"));
        Assert.That(Schemas.Validate("EntryPage", page, closed: true), Is.Empty);

        var entries = JsonNode.Parse(page)!["entries"]!.AsArray();
        var back = entries.Where(entry => entry!["returnReason"] is not null).ToList();
        foreach (var debit in back)
        {
            var credit = entries.Single(entry => (string?)entry!["entryId"] == (string?)debit!["returnOf"])!;
            Assert.That(((string?)debit!["direction"], (string?)credit["direction"]), Is.EqualTo(("DBIT", "CRDT")));
            Assert.That(credit["counterparty"], Is.Not.Null);
            foreach (var field in new[] { "amount", "counterparty", "reference" })
            {
                Assert.That(JsonNode.DeepEquals(debit[field], credit[field]), Is.True, field);
            }
        }

        Assert.That(
            back.Select(entry => ((string?)entry!["returnReason"], entry["endToEndId"] is not null)),
            Is.EquivalentTo(new[] { ("MS02", true), ("FOCR", false) }));
    }

    [TestCase("Return instructions", new[] { "AG09", "FF12", "AM04" })]
    [TestCase("Payments in the feed", new[] { "MS02", "FOCR", "AC01", "AC04", "AC06", "AG01", "MD07", "MS03" })]
    public void The_description_has_a_section_that_lists_each_code(string heading, string[] codes)
    {
        var section = Introduction.Section(heading);

        foreach (var code in codes)
        {
            Assert.That(section, Does.Contain($"| `{code}` |"));
        }
    }

    [Test]
    public void A_return_instruction_is_taken() => Assert.That(Schemas.Validate("ReturnInstruction", Instruction, closed: true), Is.Empty);

    private static IEnumerable<TestCaseData> OtherInstructions()
    {
        yield return Case("no instructionId", "\"instructionId\": \"7b1d4e9c2a5f4d3e8c6b0a1f9e2d3c4b\", ", "");
        yield return Case("no returnOf", ", \"returnOf\": \"1678360789cf84139e88815b3e10fd19\"", "");
        yield return Case("a returnOf of 36 characters", "1678360789cf84139e88815b3e10fd19", new string('a', 36));
        yield return Case("an empty returnOf", "1678360789cf84139e88815b3e10fd19", "");
        yield return Case("a returnOf with an underscore", "1678360789cf84139e88815b3e10fd19", "1678_3607");
        yield return Case("a field payee", " }", ", \"payee\": { \"name\": \"Aroha Ngāta\", \"account\": \"12-3456-0123456-000\" } }");
        yield return Case("a field amount", " }", ", \"amount\": { \"amount\": \"250.00\", \"currency\": \"NZD\" } }");
        yield return Case("a field reference", " }", ", \"reference\": \"INV 20417\" }");

        static TestCaseData Case(string name, string old, string changed) => new TestCaseData(old, changed).SetName($"ReturnInstruction refuses {name}");
    }

    [TestCaseSource(nameof(OtherInstructions))]
    public void Another_instruction_is_refused(string old, string changed)
    {
        var instruction = Instruction.Replace(old, changed, StringComparison.Ordinal);
        Assert.That(instruction, Is.Not.EqualTo(Instruction), "nothing was changed");

        Assert.That(Schemas.Validate("ReturnInstruction", instruction), Is.Not.Empty);
    }
}
