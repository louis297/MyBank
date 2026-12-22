namespace MyBank.Contract.Tests;

/// <summary>CH3, Test list, R1 and R6: what the contract's files say of the statement feed, with no bank.</summary>
public sealed class StatementFeedFilesTests
{
    private static readonly string Root = RepositoryRoot.Find();
    private static readonly ContractSchemas Schemas = ContractSchemas.Real();

    private const string Six =
        """
        "entryId": "bb7d0cf1ee44aca0bcc0f739b77b935f", "direction": "CRDT", "amount": { "amount": "12500.00", "currency": "NZD" },
        "bookingDate": "2026-11-02", "valueDate": "2026-11-02", "kind": "ordinary"
        """;

    [Test]
    public void The_description_has_the_operation_list_entries()
    {
        // CH4 R55: it names no version and counts no operation, so a later contract change leaves it standing.
        var operations = Operation.All(Description.Read(Root, ContractPaths.Description(1)).Json!);

        Assert.That(
            operations.Select(operation => (operation.OperationId, operation.Place, operation.ResultSchema)),
            Has.One.EqualTo(("listEntries", "GET /v1/accounts/{accountNumber}/entries", "EntryPage")));
    }

    [Test]
    public void Each_example_of_the_feed_is_a_page_in_the_closed_reading()
    {
        // CH6 R41: it counts no example, so a later contract change leaves it standing.
        var examples = Directory.GetFiles(Path.Combine(Root, ContractPaths.Examples(1), "listEntries"), "*.response.json");

        Assert.That(examples, Is.Not.Empty);
        foreach (var example in examples)
        {
            Assert.That(Schemas.Validate("EntryPage", File.ReadAllText(example), closed: true), Is.Empty, Path.GetFileName(example));
        }
    }

    [Test]
    public void Cursor_takes_the_cursor_of_a_start_and_a_text_of_200_characters()
    {
        Passes("Cursor", "\"AQAAAAcAAAAAAAAAAA\"");
        Passes("Cursor", $"\"{new string('a', 200)}\"");
    }

    [TestCase("")]
    [TestCase("a/b")]
    [TestCase("a+b")]
    [TestCase("ab==")]
    [TestCase("a b")]
    public void Cursor_refuses(string value) => Fails("Cursor", $"\"{value}\"");

    [Test]
    public void Cursor_refuses_a_text_of_201_characters() => Fails("Cursor", $"\"{new string('a', 201)}\"");

    [TestCase("")]
    [TestCase(
        """
        , "endToEndId": "5f0c2b9e7a4d4c1f8e3a6b7d9c0e1f2a", "counterparty": { "name": "Aroha Ngāta", "account": "12-3456-0123456-000" },
        "reference": "INV 20417", "returnOf": "3a3b35e28ce04b52238cc76bf947d8b0", "returnReason": "AC04"
        """)]
    public void Entry_takes_the_six_fields_and_all_eleven(string more)
    {
        Passes("Entry", $$"""{ {{Six}}{{more}} }""");
        Assert.That(Schemas.Validate("Entry", $$"""{ {{Six}}{{more}} }""", closed: true), Is.Empty);
    }

    [TestCase(", \"kind\": \"ordinary\"", "")]
    [TestCase("\"CRDT\"", "\"credit\"")]
    [TestCase("\"amount\": \"12500.00\"", "\"amount\": 12500.00")]
    [TestCase("\"bookingDate\": \"2026-11-02\"", "\"bookingDate\": \"2026-11-02T00:00:00Z\"")]
    [TestCase("\"ordinary\"", "\"ordinary\", \"returnReason\": \"AC040\"")]
    [TestCase("\"ordinary\"", "\"ordinary\", \"counterparty\": { \"name\": \"Aroha Ngāta\" }")]
    public void Entry_refuses(string old, string changed)
    {
        var entry = Six.Replace(old, changed, StringComparison.Ordinal);
        Assert.That(entry, Is.Not.EqualTo(Six), "nothing was changed");
        Fails("Entry", $$"""{ {{entry}} }""");
    }

    [TestCase("\"kind\": \"ordinary\"", "\"kind\": \"fee\"")]
    [TestCase("\"kind\": \"ordinary\"", "\"kind\": \"ordinary\", \"note\": \"new\"")]
    public void Entry_takes_what_a_later_version_adds_and_the_closed_reading_refuses_it(string old, string changed)
    {
        var entry = $$"""{ {{Six.Replace(old, changed, StringComparison.Ordinal)}} }""";

        Passes("Entry", entry);
        Assert.That(Schemas.Validate("Entry", entry, closed: true), Is.Not.Empty);
    }

    private static void Passes(string schema, string value) =>
        Assert.That(Schemas.Validate(schema, value), Is.Empty, $"{schema} should take {value}");

    private static void Fails(string schema, string value) =>
        Assert.That(Schemas.Validate(schema, value), Is.Not.Empty, $"{schema} should refuse {value}");
}
