using System.Text.Json;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R23 and R24: the form of a data file, of a text and of an amount.</summary>
public sealed class FormTests : ExtractFixture
{
    [Test]
    public async Task A_data_file_is_UTF_8_with_no_mark_and_each_line_is_one_object_and_ends_with_a_line_feed()
    {
        Fill();

        await IsMade();

        foreach (var file in Directory.EnumerateFiles(Folder, "*.jsonl"))
        {
            var bytes = await File.ReadAllBytesAsync(file);
            Assert.That(bytes.Take(3), Is.Not.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF }), file);
            var text = new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            Assert.That(text, Does.EndWith("}\n").And.Not.Contain("\r"), file);
            var lines = text.Split('\n')[..^1];
            Assert.That(lines, Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal), file);
            var members = lines.Select(line => string.Join(',', JsonDocument.Parse(line).RootElement.EnumerateObject().Select(member => member.Name))).Distinct().ToList();
            Assert.That(members, Is.EqualTo(new[] { string.Join(',', Members[Path.GetFileName(file)]) }), file);
        }
    }

    /// <summary>The tables of the spec: the members of a record of each file, in their order.</summary>
    private static readonly Dictionary<string, string[]> Members = new()
    {
        ["customers.jsonl"] =
        [
            "externalId", "status", "legalForm", "firstname", "lastname", "fullname", "displayName", "activationDate", "submittedOnDate", "activatedOnDate", "closedOnDate",
        ],
        ["identifiers.jsonl"] = ["client", "documentType", "documentKey", "status"],
        ["accounts.jsonl"] =
        [
            "externalId", "client", "product", "currency", "status", "subStatus", "submittedOnDate", "approvedOnDate", "activatedOnDate", "closedOnDate",
            "nominalAnnualInterestRate", "withHoldTax", "allowOverdraft", "taxGroup", "lastActiveTransactionDate", "savingsAmountOnHold", "accountBalance", "availableBalance",
            "totalDeposits", "totalWithdrawals", "totalInterestEarned", "totalInterestPosted", "totalWithholdTax", "interestNotPosted", "lastInterestCalculationDate",
            "interestPostedTillDate",
        ],
        ["transactions.jsonl"] =
        [
            "account", "date", "submittedOnDate", "transactionType", "entryType", "amount", "runningBalance", "reversed", "externalId", "released",
        ],
        ["gl-accounts.jsonl"] = ["glCode", "name", "type", "usage", "disabled", "manualEntriesAllowed", "runningBalance", "runningBalanceDate"],
        ["products.jsonl"] =
        [
            "shortName", "name", "currency", "decimalPlaces", "nominalAnnualInterestRate", "interestCompoundingPeriodType", "interestPostingPeriodType",
            "interestCalculationType", "interestCalculationDaysInYearType", "withHoldTax", "allowOverdraft", "isDormancyTrackingActive", "taxGroup", "accountingRule",
            "accountingMappings",
        ],
        ["taxes.jsonl"] = ["group", "component", "percentage", "creditAccount", "startDate"],
    };

    [Test]
    public async Task A_kind_with_no_record_is_an_empty_file()
    {
        Bank.BusinessDate = SmallBank.Open;

        await IsMade();

        Assert.That(new FileInfo(Path.Combine(Folder, "identifiers.jsonl")).Length, Is.Zero);
    }

    [TestCase("Zoë O'Neil <&+> 𝄞 \u2028", "Zoë O'Neil <&+> 𝄞 \u2028")]
    [TestCase("a\"b\\c", "a\\\"b\\\\c")]
    [TestCase("a\nb\rc\td\u0001\u007f", "a\\nb\\rc\\td\\u0001\u007f")]
    public void A_character_is_escaped_only_where_JSON_asks_for_it(string text, string written)
    {
        var line = new JsonLine().Text("name", text).Text("nothing", null).ToString();

        Assert.That(line, Is.EqualTo($"{{\"name\":\"{written}\",\"nothing\":null}}"));
        Assert.That(JsonDocument.Parse(line).RootElement.GetProperty("name").GetString(), Is.EqualTo(text));
    }

    [TestCase("0", true)]
    [TestCase("0.000000", true)]
    [TestCase("-0.00", true)]
    [TestCase("250000.000000", false)]
    [TestCase("-37.500000", false)]
    [TestCase("0.010000", false)]
    public void An_amount_keeps_the_digits_it_was_read_with(string digits, bool isZero)
    {
        var amount = Amount.Of(digits);

        Assert.That(amount?.Text, Is.EqualTo(digits));
        Assert.That(amount?.IsZero, Is.EqualTo(isZero));
    }

    [TestCase("1.0E+3")]
    [TestCase("1e3")]
    public void A_number_with_an_exponent_is_no_amount(string number) => Assert.That(Amount.Of(number), Is.Null);
}
