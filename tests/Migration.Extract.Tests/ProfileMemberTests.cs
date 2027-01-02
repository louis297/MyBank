using System.Text;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG2 R5 to R8: the form of a data profile, and what it says of each member of each file.</summary>
public sealed class ProfileMemberTests : ProfileFixture
{
    /// <summary>The table "The kind of each member" of the spec, in the order of the tables of MG4.</summary>
    private static readonly string[] Members =
    [
        "accounts.jsonl externalId key", "accounts.jsonl client key", "accounts.jsonl product code", "accounts.jsonl currency code", "accounts.jsonl status code",
        "accounts.jsonl subStatus code", "accounts.jsonl submittedOnDate date", "accounts.jsonl approvedOnDate date", "accounts.jsonl activatedOnDate date",
        "accounts.jsonl closedOnDate date", "accounts.jsonl nominalAnnualInterestRate code", "accounts.jsonl withHoldTax code", "accounts.jsonl allowOverdraft code",
        "accounts.jsonl taxGroup code", "accounts.jsonl lastActiveTransactionDate date", "accounts.jsonl savingsAmountOnHold amount", "accounts.jsonl accountBalance amount",
        "accounts.jsonl availableBalance amount", "accounts.jsonl totalDeposits amount", "accounts.jsonl totalWithdrawals amount", "accounts.jsonl totalInterestEarned amount",
        "accounts.jsonl totalInterestPosted amount", "accounts.jsonl totalWithholdTax amount", "accounts.jsonl interestNotPosted amount",
        "accounts.jsonl lastInterestCalculationDate date", "accounts.jsonl interestPostedTillDate date",
        "customers.jsonl externalId key", "customers.jsonl status code", "customers.jsonl legalForm code", "customers.jsonl firstname text", "customers.jsonl lastname text",
        "customers.jsonl fullname text", "customers.jsonl displayName text", "customers.jsonl activationDate date", "customers.jsonl submittedOnDate date",
        "customers.jsonl activatedOnDate date", "customers.jsonl closedOnDate date",
        "gl-accounts.jsonl glCode key", "gl-accounts.jsonl name text", "gl-accounts.jsonl type code", "gl-accounts.jsonl usage code", "gl-accounts.jsonl disabled code",
        "gl-accounts.jsonl manualEntriesAllowed code", "gl-accounts.jsonl runningBalance amount", "gl-accounts.jsonl runningBalanceDate date",
        "identifiers.jsonl client key", "identifiers.jsonl documentType code", "identifiers.jsonl documentKey text", "identifiers.jsonl status code",
        "products.jsonl shortName key", "products.jsonl name text", "products.jsonl currency code", "products.jsonl decimalPlaces code",
        "products.jsonl nominalAnnualInterestRate code", "products.jsonl interestCompoundingPeriodType code", "products.jsonl interestPostingPeriodType code",
        "products.jsonl interestCalculationType code", "products.jsonl interestCalculationDaysInYearType code", "products.jsonl withHoldTax code",
        "products.jsonl allowOverdraft code", "products.jsonl isDormancyTrackingActive code", "products.jsonl taxGroup code", "products.jsonl accountingRule code",
        "products.jsonl accountingMappings code",
        "taxes.jsonl group code", "taxes.jsonl component code", "taxes.jsonl percentage code", "taxes.jsonl creditAccount code", "taxes.jsonl startDate date",
        "transactions.jsonl account key", "transactions.jsonl date date", "transactions.jsonl submittedOnDate date", "transactions.jsonl transactionType code",
        "transactions.jsonl entryType code", "transactions.jsonl amount amount", "transactions.jsonl runningBalance amount", "transactions.jsonl reversed code",
        "transactions.jsonl externalId key", "transactions.jsonl released code",
    ];

    [Test]
    public async Task Every_member_of_every_file_has_one_line_with_its_kind_in_the_order_of_the_tables()
    {
        var lines = await LinesOf(WrittenExtract.Small());

        Assert.That(
            lines.Where(line => line.StartsWith("member ", StringComparison.Ordinal)).Select(line => line["member ".Length..line.IndexOf(" empty ", StringComparison.Ordinal)]),
            Is.EqualTo(Members));
        Assert.That(lines[10], Does.StartWith("member "), "after the seven lines of the records");
    }

    [Test]
    public async Task The_file_is_UTF_8_with_no_mark_and_each_line_ends_with_a_line_feed()
    {
        var extract = WrittenExtract.Small();
        extract.Customer(WrittenExtract.First)["displayName"] = "Zoë 𝄞 White";

        var lines = await LinesOf(extract);

        var bytes = await File.ReadAllBytesAsync(ProfileFile);
        Assert.That(bytes.Take(3), Is.Not.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF }));
        var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        Assert.That(text, Does.StartWith("data-profile 1\n").And.EndWith("\n").And.Not.Contain("\r"));
        Assert.That(lines, Does.Contain("shape customers.jsonl displayName 1 Aa 𝄞 Aa").And.None.Empty);
    }

    [Test]
    public async Task A_key_has_the_number_of_its_values_and_the_lowest_and_the_highest()
    {
        var lines = await LinesOf(WrittenExtract.Small());

        Assert.That(Below(lines, "customers.jsonl externalId"), Is.EqualTo(new[] { "member customers.jsonl externalId key empty 0", "keys customers.jsonl externalId 3 C000004 C000006" }));
        Assert.That(Below(lines, "accounts.jsonl client"), Is.EqualTo(new[] { "member accounts.jsonl client key empty 0", "keys accounts.jsonl client 3 C000004 C000006" }));
        Assert.That(
            Below(lines, "transactions.jsonl externalId"),
            Is.EqualTo(new[] { "member transactions.jsonl externalId key empty 2", "keys transactions.jsonl externalId 6 GEN-00001 GEN-00008" }),
            "the interest posting and the tax have none");
    }

    [Test]
    public async Task A_code_has_each_of_its_values_with_the_number_of_its_records()
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson("C000004", "David", "White");
        extract.AddAccount("99-0001-0000037-000", "C000004");
        extract.AddAccount("99-0001-0000037-001", "C000004", "SUSD");
        extract.AddAccount("99-0001-0000045-000", "C000004", status: "closed")["withHoldTax"] = false;
        extract.Account("99-0001-0000045-000")["taxGroup"] = null;

        var lines = await LinesOf(extract);

        Assert.That(Below(lines, "accounts.jsonl status"), Is.EqualTo(new[]
        {
            "member accounts.jsonl status code empty 0",
            "value accounts.jsonl status 2 savingsAccountStatusType.active",
            "value accounts.jsonl status 1 savingsAccountStatusType.closed",
        }));
        Assert.That(Below(lines, "accounts.jsonl taxGroup"), Is.EqualTo(new[]
        {
            "member accounts.jsonl taxGroup code empty 1",
            "value accounts.jsonl taxGroup 1 Withholding tax (NZD)",
            "value accounts.jsonl taxGroup 1 Withholding tax (USD)",
        }));
        Assert.That(Below(lines, "accounts.jsonl withHoldTax"), Is.EqualTo(new[]
        {
            "member accounts.jsonl withHoldTax code empty 0", "value accounts.jsonl withHoldTax 1 false", "value accounts.jsonl withHoldTax 2 true",
        }));
        Assert.That(Below(lines, "accounts.jsonl nominalAnnualInterestRate"), Is.EqualTo(new[]
        {
            "member accounts.jsonl nominalAnnualInterestRate code empty 0",
            "value accounts.jsonl nominalAnnualInterestRate 1 1.825000",
            "value accounts.jsonl nominalAnnualInterestRate 2 3.650000",
        }), "a rate is written as the extract has it");
        Assert.That(Below(lines, "products.jsonl decimalPlaces"), Is.EqualTo(new[] { "member products.jsonl decimalPlaces code empty 0", "value products.jsonl decimalPlaces 2 2" }));
    }

    [Test]
    public async Task Each_pair_of_the_accounting_mappings_is_one_value_and_a_product_with_none_is_empty()
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.Product("SUSD")["accountingMappings"] = new System.Text.Json.Nodes.JsonObject();

        var lines = await LinesOf(extract);

        Assert.That(Below(lines, "products.jsonl accountingMappings"), Is.EqualTo(new[]
        {
            "member products.jsonl accountingMappings code empty 1",
            "value products.jsonl accountingMappings 1 interestOnSavingsAccount=5010-NZD",
            "value products.jsonl accountingMappings 1 savingsControlAccount=2010-NZD",
            "value products.jsonl accountingMappings 1 savingsReferenceAccount=1010-NZD",
        }));
    }

    [Test]
    public async Task A_date_has_the_earliest_and_the_latest_and_one_that_is_empty_everywhere_has_no_such_line()
    {
        var extract = WrittenExtract.Small();
        extract.AddAccount("99-0001-0000010-000", WrittenExtract.Second, status: "closed");
        extract.Customer(WrittenExtract.Second)["activationDate"] = "2025-03-22";

        var lines = await LinesOf(extract);

        Assert.That(
            Below(lines, "accounts.jsonl closedOnDate"), Is.EqualTo(new[] { "member accounts.jsonl closedOnDate date empty 4", "dates accounts.jsonl closedOnDate 2026-11-20 2026-11-20" }));
        Assert.That(
            Below(lines, "customers.jsonl activationDate"),
            Is.EqualTo(new[] { "member customers.jsonl activationDate date empty 0", "dates customers.jsonl activationDate 2025-03-22 2026-11-01" }));
        Assert.That(Below(lines, "customers.jsonl closedOnDate"), Is.EqualTo(new[] { "member customers.jsonl closedOnDate date empty 3" }));
        Assert.That(Below(lines, "accounts.jsonl totalDeposits"), Is.EqualTo(new[] { "member accounts.jsonl totalDeposits amount empty 5" }));
    }

    [Test]
    public async Task An_amount_has_the_lowest_the_highest_how_many_are_below_zero_and_the_most_places()
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson("C000004", "David", "White");
        extract.AddAccount("99-0001-0000037-000", "C000004", balance: "-37.500000");
        extract.AddAccount("99-0001-0000045-000", "C000004", balance: "0");
        extract.AddAccount("99-0001-0000053-000", "C000004", balance: "4919.204000");

        var lines = await LinesOf(extract);

        Assert.That(
            Below(lines, "accounts.jsonl accountBalance"),
            Is.EqualTo(new[] { "member accounts.jsonl accountBalance amount empty 0", "amounts accounts.jsonl accountBalance -37.5 4919.204 below-zero 1 places 3" }));
    }

    [Test]
    public async Task A_text_has_its_shortest_and_its_longest_length_and_each_of_its_shapes()
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson("C000004", "David", "White");
        extract.AddPerson("C000005", "DAVID", "WHITE");
        extract.AddPerson("C000006", "Zoë", "O'Neil");
        extract.AddEntity("C000007", "Demo Corporate 1 Limited");

        var lines = await LinesOf(extract);

        Assert.That(Below(lines, "customers.jsonl displayName"), Is.EqualTo(new[]
        {
            "member customers.jsonl displayName text empty 0",
            "lengths customers.jsonl displayName 10 24",
            "shape customers.jsonl displayName 1 A A",
            "shape customers.jsonl displayName 1 Aa A'Aa",
            "shape customers.jsonl displayName 1 Aa Aa",
            "shape customers.jsonl displayName 1 Aa Aa 9 Aa",
        }));
        Assert.That(Below(lines, "customers.jsonl fullname").Take(2), Is.EqualTo(new[] { "member customers.jsonl fullname text empty 3", "lengths customers.jsonl fullname 24 24" }));
    }

    /// <summary>A text of no characters is empty, as null is.</summary>
    [Test]
    public async Task A_text_of_no_characters_counts_as_empty()
    {
        var extract = WrittenExtract.Small();
        extract.Customer(WrittenExtract.First)["firstname"] = string.Empty;

        var lines = await LinesOf(extract);

        Assert.That(
            Below(lines, "customers.jsonl firstname"),
            Is.EqualTo(new[] { "member customers.jsonl firstname text empty 2", "lengths customers.jsonl firstname 4 4", "shape customers.jsonl firstname 1 Aa" }));
    }

    /// <summary>What would end a line or a field is written with its number, so a line stays a line.</summary>
    [Test]
    public async Task A_control_character_in_a_value_or_a_shape_and_a_space_in_a_key_are_written_with_their_numbers()
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson("C 4\n", "David", "White")["displayName"] = "David\nWhite\u0085";
        extract.Records["taxes.jsonl"][0]["component"] = "a\tb c";

        var lines = await LinesOf(extract);

        Assert.That(lines, Does.Contain(@"keys customers.jsonl externalId 1 C\u00204\u000a C\u00204\u000a"));
        Assert.That(lines, Does.Contain(@"shape customers.jsonl displayName 1 Aa\u000aAa\u0085"));
        Assert.That(lines, Does.Contain(@"value taxes.jsonl component 1 a\u0009b c"));
    }

    /// <summary>A backslash begins what is written with its number, so it is written with its own: a text reads back as it was.</summary>
    [Test]
    public async Task A_backslash_is_written_with_its_number_too()
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson(@"C\u00204", "David", "White");
        extract.Records["taxes.jsonl"][0]["component"] = @"a\u0009b c";

        var lines = await LinesOf(extract);

        Assert.That(lines, Does.Contain(@"keys customers.jsonl externalId 1 C\u005cu00204 C\u005cu00204"));
        Assert.That(lines, Does.Contain(@"value taxes.jsonl component 1 a\u005cu0009b c"));
    }

    [Test]
    public async Task No_line_and_no_output_holds_a_name_or_a_tax_number()
    {
        var extract = WrittenExtract.Small();
        extract.AddPerson("C000007", "Zoë", "O'Neil", "applied for C000123");
        extract.AddPerson("C000008", "Quentin", "Xu", "49-091-850");

        var lines = await LinesOf(extract);

        foreach (var text in new[] { "Zoë", "Neil", "Quentin", "Xu", "applied", "091", "49091850", "C000123", "White", "Demo" })
        {
            Assert.That(string.Join('\n', lines) + Output + Error, Does.Not.Contain(text));
        }

        Assert.That(lines, Does.Contain("shape identifiers.jsonl documentKey 1 a a A9").And.Contain("shape identifiers.jsonl documentKey 1 9-9-9"));
    }

    [TestCase("David White", "Aa Aa")]
    [TestCase("Zoë O'Neil", "Aa A'Aa")]
    [TestCase("DAVID WHITE", "A A")]
    [TestCase("49-091-850", "9-9-9")]
    [TestCase("applied for C000123", "a a A9")]
    [TestCase("", "")]
    [TestCase("a1B2", "a9A9")]
    [TestCase("   ", "   ")]
    [TestCase("ÉÇ ß中文", "A a")]
    [TestCase("𝐀𝐁𝐜 ٣٤", "Aa 9")]
    public void The_shape_of_a_text_keeps_no_letter_and_no_digit(string text, string shape) => Assert.That(Shape.Of(text), Is.EqualTo(shape));

    /// <summary>The line of a member, and the lines that follow it.</summary>
    private static string[] Below(string[] lines, string member)
    {
        var at = Array.FindIndex(lines, line => line.StartsWith($"member {member} ", StringComparison.Ordinal));
        Assert.That(at, Is.Not.Negative, $"the member {member} has a line");
        return [lines[at], .. lines.Skip(at + 1).TakeWhile(line => !line.StartsWith("member ", StringComparison.Ordinal) && !line.StartsWith("findings ", StringComparison.Ordinal))];
    }
}
