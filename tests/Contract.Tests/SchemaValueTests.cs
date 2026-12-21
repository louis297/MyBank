using System.Text.Json;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH1, Test list, R7 and R8: the shared schemas by value, each value checked against its schema as the real
/// description has it; a length counted in code points; and the closed reading.
/// </summary>
public sealed class SchemaValueTests
{
    private static readonly ContractSchemas Schemas = ContractSchemas.Real();

    private static readonly string Plane2 = char.ConvertFromUtf32(0x20000);

    [TestCase("""{ "amount": "10.50", "currency": "NZD" }""")]
    [TestCase("""{ "amount": "-0.01", "currency": "USD" }""")]
    [TestCase("""{ "amount": "0", "currency": "JPY" }""")]
    [TestCase("""{ "amount": "1050", "currency": "JPY" }""")]
    public void Money_takes(string value) => Passes("Money", value);

    [TestCase("""{ "amount": 10.50, "currency": "NZD" }""")]
    [TestCase("""{ "amount": "1e3", "currency": "NZD" }""")]
    [TestCase("""{ "amount": "+1.00", "currency": "NZD" }""")]
    [TestCase("""{ "amount": "010.50", "currency": "NZD" }""")]
    [TestCase("""{ "amount": ".50", "currency": "NZD" }""")]
    [TestCase("""{ "amount": "1,000.00", "currency": "NZD" }""")]
    [TestCase("""{ "amount": "10.50", "currency": "nzd" }""")]
    [TestCase("""{ "amount": "10.50" }""")]
    [TestCase("""{ "amount": "10.50", "currency": "NZD", "direction": "credit" }""")]
    public void Money_refuses(string value) => Fails("Money", value);

    [TestCase("\"0af7651916cd43dd8448eb211c80319c\"")]
    [TestCase("\"A-1\"")]
    [TestCase("\"abcdefghijklmnopqrstuvwxyz012345678\"")]
    public void Id_takes(string value) => Passes("Id", value);

    [TestCase("\"\"")]
    [TestCase("\"abcdefghijklmnopqrstuvwxyz0123456789\"")]
    [TestCase("\"abc def\"")]
    [TestCase("\"abc_def\"")]
    public void Id_refuses(string value) => Fails("Id", value);

    [Test]
    public void Business_date_takes_a_date() => Passes("BusinessDate", "\"2026-12-21\"");

    [TestCase("\"2026-12-21T00:00:00Z\"")]
    [TestCase("\"21/12/2026\"")]
    [TestCase("\"2026-1-5\"")]
    public void Business_date_refuses(string value) => Fails("BusinessDate", value);

    [Test]
    public void Instant_takes_whole_seconds_in_utc() => Passes("Instant", "\"2026-12-21T01:02:03Z\"");

    [TestCase("\"2026-12-21T01:02:03+13:00\"")]
    [TestCase("\"2026-12-21T01:02:03.5Z\"")]
    [TestCase("\"2026-12-21 01:02:03Z\"")]
    public void Instant_refuses(string value) => Fails("Instant", value);

    [TestCase("Te Whānau o Waipareira")]
    [TestCase("銀行の口座")]
    [TestCase("𠀀 and more")]
    public void Text_takes(string value) => Passes("Text", JsonSerializer.Serialize(value));

    [TestCase("")]
    [TestCase("a\tb")]
    [TestCase("a\nb")]
    [TestCase("a\u2028b")]
    [TestCase("a\uFFFEb")]
    public void Text_refuses(string value) => Fails("Text", JsonSerializer.Serialize(value));

    [Test]
    public void Account_number_takes_its_one_spelling() => Passes("AccountNumber", "\"99-0001-0000045-000\"");

    [TestCase("\"9900010000045000\"")]
    [TestCase("\"99-0001-0000045-00\"")]
    [TestCase("\"99 0001 0000045 000\"")]
    public void Account_number_refuses(string value) => Fails("AccountNumber", value);

    [Test]
    public void Error_takes_each_example_of_the_errors()
    {
        var folder = Path.Combine(RepositoryRoot.Find(), ContractPaths.Examples(1), "errors");
        var examples = Directory.GetFiles(folder, "*.json");

        Assert.That(examples, Is.Not.Empty);
        foreach (var example in examples)
        {
            Passes("Error", File.ReadAllText(example));
        }
    }

    [Test]
    public void Error_takes_a_kind_that_the_description_does_not_list() =>
        Passes("Error", Error("\"kind\": \"somethingNew\""));

    [Test]
    public void Error_takes_a_member_that_it_does_not_have() =>
        Passes("Error", Error("\"kind\": \"unknownRoute\", \"type\": \"about:blank\""));

    [TestCase("""{ "status": 404, "kind": "unknownRoute", "title": "No such route in the contract." }""")]
    [TestCase("""{ "status": "404", "kind": "unknownRoute", "title": "No such route in the contract.", "traceId": "0af7651916cd43dd8448eb211c80319c" }""")]
    [TestCase("""{ "status": 200, "kind": "unknownRoute", "title": "No such route in the contract.", "traceId": "0af7651916cd43dd8448eb211c80319c" }""")]
    [TestCase("""{ "status": 404, "kind": "unknownRoute", "title": "No such route in the contract.", "detail": null, "traceId": "0af7651916cd43dd8448eb211c80319c" }""")]
    public void Error_refuses(string value) => Fails("Error", value);

    [Test]
    public void A_length_is_counted_in_code_points()
    {
        using var copy = ContractCopy.Make();
        copy.Replace(ContractCopy.Description, "\n  schemas:\n", """

              schemas:
                Short:
                  description: A short name.
                  type: object
                  properties:
                    name:
                      description: The name.
                      x-origin: bank
                      $ref: '#/components/schemas/Text'
                      maxLength: 5

            """);
        var schemas = ContractSchemas.Of(Description.Read(copy.Root, ContractCopy.Description).Json!);

        Assert.That(schemas.Validate("Short", JsonSerializer.Serialize(new { name = string.Concat(Enumerable.Repeat(Plane2, 5)) })), Is.Empty);
        Assert.That(schemas.Validate("Short", """{ "name": "abcdef" }"""), Is.Not.Empty);
    }

    [Test]
    public void Under_the_closed_reading_error_refuses_a_kind_that_the_description_does_not_list() =>
        Assert.That(Schemas.Validate("Error", Error("\"kind\": \"somethingNew\""), closed: true), Is.Not.Empty);

    [Test]
    public void Under_the_closed_reading_error_refuses_a_member_that_it_does_not_have() =>
        Assert.That(Schemas.Validate("Error", Error("\"kind\": \"unknownRoute\", \"type\": \"about:blank\""), closed: true), Is.Not.Empty);

    [Test]
    public void Under_the_closed_reading_error_takes_an_error_as_the_bank_writes_it() =>
        Assert.That(Schemas.Validate("Error", Error("\"kind\": \"unknownRoute\""), closed: true), Is.Empty);

    private static string Error(string kindAndMore) =>
        $$"""{ "status": 404, {{kindAndMore}}, "title": "No such route in the contract.", "traceId": "0af7651916cd43dd8448eb211c80319c" }""";

    private static void Passes(string schema, string value) =>
        Assert.That(Schemas.Validate(schema, value), Is.Empty, $"{schema} should take {value}");

    private static void Fails(string schema, string value) =>
        Assert.That(Schemas.Validate(schema, value), Is.Not.Empty, $"{schema} should refuse {value}");
}
