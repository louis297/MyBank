using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG9 R15 and R16, and MG5 R35: the cleansing report of a package, as text, in form 2.</summary>
public sealed class CleansingReportTests : PackageFixture
{
    private const string Report = "cleansing.txt";

    [Test]
    public async Task With_nothing_to_do_it_has_eleven_rules_with_none_and_the_sums_of_the_three_that_move_money()
    {
        Assert.That(await LinesOf(Report, WrittenExtract.Small()), Is.EqualTo(new[]
        {
            "cleansing-report 2",
            "rule CR1 0",
            "rule CR2 0", "sum CR2 NZD 0", "sum CR2 USD 0",
            "rule CR3 0", "sum CR3 NZD 0", "sum CR3 USD 0",
            "rule CR4 0",
            "rule CR5 0",
            "rule CR6 0",
            "rule CR7 0", "sum CR7 NZD 0", "sum CR7 USD 0",
            "rule CR8 0",
            "rule CR9 0",
            "rule CR10 0",
            "rule CR11 0",
        }));
    }

    [Test]
    public async Task Each_rule_that_held_has_its_records_under_it_in_ordinal_order_and_then_its_sums()
    {
        Assert.That(await LinesOf(Report, WithEveryRule()), Is.EqualTo(new[]
        {
            "cleansing-report 2",
            "rule CR1 1",
            "named CR1 99-0001-0000061-000 NZD",
            "rule CR2 2",
            "named CR2 99-0001-0000061-001 USD 0.79 2026-11-18",
            "named CR2 99-0001-0000061-002 NZD 1.53 none",
            "sum CR2 NZD 1.53",
            "sum CR2 USD 0.79",
            "rule CR3 1",
            "named CR3 99-0001-0000061-003 C000004 NZD 0.87",
            "sum CR3 NZD 0.87",
            "sum CR3 USD 0",
            "rule CR4 1",
            "named CR4 99-0001-0000061-004 NZD",
            "rule CR5 3",
            "named CR5 99-0001-0000037-000 3.65 4.38 SNZD SNZD-OLD",
            "named CR5 99-0001-0000045-000 3.65 4.38 SNZD SNZD-OLD",
            "named CR5 99-0001-0000053-000 3.65 4.38 SNZD SNZD-OLD",
            "rule CR6 1",
            "named CR6 99-0001-0000045-000",
            "rule CR7 2",
            "named CR7 99-0001-0000037-001 USD 500.005 500 -0.005",
            "named CR7 99-0001-0000053-000 NZD -344.54 1000 1344.54",
            "sum CR7 NZD 1344.54",
            "sum CR7 USD -0.005",
            "rule CR8 2",
            "named CR8 C000007 held",
            "named CR8 C000008 none",
            "rule CR9 1",
            "named CR9 C000005",
            "rule CR10 1",
            "named CR10 C000006 text",
            "rule CR11 2",
            "named CR11 C000004 C000005",
            "named CR11 C000005 C000004",
        }));
    }

    /// <summary>Nothing holds the number of what is left out to its form, and a field of a line has no space.</summary>
    [Test]
    public async Task A_number_with_a_space_of_a_customer_that_is_left_out_stays_one_field()
    {
        var extract = WrittenExtract.Small();
        extract.AddPerson("X 1", "Tom", "Black");
        extract.AddAccount("99 1", "X 1", balance: "0.870000", status: "closed");

        var lines = await LinesOf(Report, Balanced(extract));

        Assert.That(lines.Where(line => line.StartsWith("named", StringComparison.Ordinal)), Is.EqualTo(new[] { "named CR3 99\\u00201 X\\u00201 NZD 0.87", "named CR8 X\\u00201 none" }));
    }

    /// <summary>The reader takes every backslash with "u" and four digits behind it for an escape, so one that the legacy bank has is escaped itself.</summary>
    [Test]
    public async Task A_number_with_a_backslash_is_not_taken_for_an_escape()
    {
        var extract = WrittenExtract.Small();
        extract.AddPerson(@"X\u00201", "Tom", "Black");

        Assert.That(await NamedBy("CR8", extract), Is.EqualTo(new[] { @"X\u005cu00201 none" }));
    }

    /// <summary>MG5 R35: the control totals count the accounts of each currency, in any state.</summary>
    [Test]
    public async Task An_account_in_dollars_that_CR1_or_CR4_leaves_out_is_named_with_its_currency()
    {
        var extract = WrittenExtract.Small();
        extract.AddAccount("99-0001-0000061-000", WrittenExtract.First, "SUSD", status: "closed");
        extract.AddAccount("99-0001-0000061-001", WrittenExtract.First, "SUSD", status: "submitted.and.pending.approval");

        var lines = await LinesOf(Report, extract);

        Assert.That(
            lines.Where(line => line.StartsWith("named", StringComparison.Ordinal)), Is.EqualTo(new[] { "named CR1 99-0001-0000061-000 USD", "named CR4 99-0001-0000061-001 USD" }));
    }

    [Test]
    public async Task It_holds_no_name_and_no_tax_number()
    {
        await LinesOf(Report, WithEveryRule());

        var text = await File.ReadAllTextAsync(Path.Combine(Folder, Report));
        Assert.That(text, Does.Not.Contain("Zoë").And.Not.Contain("Neil").And.Not.Contain("091").And.Not.Contain("49091850").And.Not.Contain("applied"));
    }

    /// <summary>R11: the transform is the last code of a migration that knows Fineract's words.</summary>
    [Test]
    public async Task No_file_of_a_package_holds_a_word_of_the_legacy_cores()
    {
        await LinesOf(Report, WithEveryRule());

        foreach (var file in Directory.EnumerateFiles(Folder))
        {
            var text = await File.ReadAllTextAsync(file);
            foreach (var word in new[] { "Type.", "Enum.", "externalId", "glCode", "shortName", "IRD number", "fineract" })
            {
                Assert.That(text.Contains(word, StringComparison.OrdinalIgnoreCase), Is.False, $"{word} in {Path.GetFileName(file)}");
            }
        }
    }

    /// <summary>The small extract, changed so that each of the eleven rules holds for something.</summary>
    private static WrittenExtract WithEveryRule()
    {
        var extract = WrittenExtract.Small();
        extract.Product("SNZD")["nominalAnnualInterestRate"] = "4.380000";
        extract.AddAccount("99-0001-0000061-000", WrittenExtract.First, status: "closed");
        var dollars = extract.AddAccount("99-0001-0000061-001", WrittenExtract.First, "SUSD", status: "closed");
        (dollars["interestNotPosted"], dollars["lastInterestCalculationDate"]) = ("0.790000", "2026-11-18");
        extract.AddAccount("99-0001-0000061-002", WrittenExtract.First, status: "closed")["interestNotPosted"] = "1.530000";
        extract.AddAccount("99-0001-0000061-003", WrittenExtract.First, balance: "0.870000", status: "closed");
        extract.AddAccount("99-0001-0000061-004", WrittenExtract.First, status: "submitted.and.pending.approval");
        extract.Account(WrittenExtract.Plain)["subStatus"] = "SavingsAccountSubStatusEnum.blockCredit";
        extract.Account(WrittenExtract.Dollars)["accountBalance"] = "500.005000";
        extract.Account(WrittenExtract.Corporate)["accountBalance"] = "-344.540000";
        extract.AddPerson("C000007", "Tom", "Black", "applied for C000007");
        extract.AddPerson("C000008", "Ann", "Green");
        extract.Customer(WrittenExtract.First)["displayName"] = "Zoë O'Neil";
        extract.TaxNumberOf(WrittenExtract.Second)["documentKey"] = "49-091-850";
        extract.TaxNumberOf(WrittenExtract.Entity)["documentKey"] = "applied for C000006";
        return Balanced(extract);
    }
}
