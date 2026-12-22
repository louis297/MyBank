using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>CH5, Test list, R1 and R6: what the contract's files say of money that arrives and of a payment that comes back, with no bank.</summary>
public sealed class SimulatedClearingFilesTests
{
    private static readonly string Root = RepositoryRoot.Find();
    private static readonly ContractSchemas Schemas = ContractSchemas.Real();

    [Test]
    public void The_example_of_a_payment_that_came_back_says_what_its_debit_says()
    {
        var page = File.ReadAllText(Path.Combine(Root, ContractPaths.Examples(1), "listEntries", "paymentAndReturn.response.json"));
        Assert.That(Schemas.Validate("EntryPage", page, closed: true), Is.Empty);

        var entries = JsonNode.Parse(page)!["entries"]!.AsArray();
        var back = entries[^1]!;
        var debit = entries.Single(entry => (string?)entry!["entryId"] == (string?)back["returnOf"])!;

        Assert.That((string?)back["returnReason"], Is.Not.Null);
        foreach (var field in new[] { "endToEndId", "counterparty", "reference" })
        {
            Assert.That(back[field], Is.Not.Null, field);
            Assert.That(JsonNode.DeepEquals(back[field], debit[field]), Is.True, field);
        }
    }

    [Test]
    public void The_description_has_a_section_on_payments_in_the_feed_that_lists_each_return_reason()
    {
        var introduction = (string)Description.Read(Root, ContractPaths.Description(1)).Json!["info"]!["description"]!;
        var from = introduction.IndexOf("## Payments in the feed", StringComparison.Ordinal);
        Assert.That(from, Is.GreaterThanOrEqualTo(0));
        var next = introduction.IndexOf("\n## ", from + 1, StringComparison.Ordinal);
        var section = next < 0 ? introduction[from..] : introduction[from..next];

        foreach (var code in new[] { "AC01", "AC04", "AC06", "AG01", "MD07", "MS03" })
        {
            Assert.That(section, Does.Contain($"| `{code}` |"));
        }
    }

    [TestCase(", \"returnOf\": \"3a3b35e28ce04b52238cc76bf947d8b0\", \"returnReason\": \"AC04\"", true)]
    [TestCase(", \"returnOf\": \"3a3b35e28ce04b52238cc76bf947d8b0\"", true)]
    [TestCase(", \"returnOf\": \"3a3b35e28ce04b52238cc76bf947d8b0\", \"returnReason\": \"AC040\"", false)]
    [TestCase(", \"returnOf\": \"3a3b35e28ce04b52238cc76bf947d8b0\", \"returnReason\": \"\"", false)]
    public void An_entry_takes_a_return_reason_of_four_characters_or_none(string more, bool passes)
    {
        var entry =
            $$"""
            { "entryId": "bb7d0cf1ee44aca0bcc0f739b77b935f", "direction": "CRDT", "amount": { "amount": "600.00", "currency": "NZD" },
              "bookingDate": "2026-11-02", "valueDate": "2026-11-02", "kind": "ordinary"{{more}} }
            """;

        Assert.That(Schemas.Validate("Entry", entry, closed: true), passes ? Is.Empty : Is.Not.Empty);
    }
}
