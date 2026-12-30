using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG2 R13, R14 and R18: the findings of a data profile, and those of customers and their tax numbers.</summary>
public sealed class CustomerFindingTests : ProfileFixture
{
    /// <summary>The words of the table of R13, in its order.</summary>
    private static readonly string[] Words =
    [
        "customer-number-unread", "customer-number-issued", "same-tax-number", "same-name", "no-tax-number", "tax-number-spelled", "tax-number-fails", "tax-number-text",
        "no-account-in-use", "account-number-unread", "account-number-issued", "rate-not-products", "state-unknown", "blocked", "closed-with-balance", "closed-with-interest",
        "balance-below-zero", "balance-fraction", "balance-not-transactions", "on-hold-not-holds", "accounts-not-gl", "unused-a-year", "last-use-not-transactions",
        "back-dated", "undone",
    ];

    [Test]
    public async Task An_extract_with_nothing_to_find_has_twenty_five_findings_each_with_none()
    {
        var lines = await LinesOf(WrittenExtract.Small());

        Assert.That(lines.TakeLast(25), Is.EqualTo(Words.Select(word => $"findings {word} 0")));
        Assert.That(lines.Where(line => line.StartsWith("found ", StringComparison.Ordinal)), Is.Empty);
        Assert.That(Output, Does.Contain("\nfound 0\n"));
    }

    [Test]
    public async Task A_number_that_is_none_and_one_that_the_new_core_issues_are_each_found_by_their_own_finding()
    {
        var extract = WrittenExtract.Small();
        extract.AddPerson("C100001", "Tom", "Black", "136410132");
        extract.AddPerson("X1", "Ann", "Green", "10000009");
        extract.AddAccount("99-0001-0500007-000", "C100001");
        extract.AddAccount("99-0001-0000038-000", "X1");

        var lines = await LinesOf(extract);

        Assert.That(Found(lines, "customer-number-unread"), Is.EqualTo(new[] { "X1" }));
        Assert.That(Found(lines, "customer-number-issued"), Is.EqualTo(new[] { "C100001" }));
        Assert.That(Found(lines, "account-number-unread"), Is.EqualTo(new[] { "99-0001-0000038-000" }));
        Assert.That(Found(lines, "account-number-issued"), Is.EqualTo(new[] { "99-0001-0500007-000" }));
        Assert.That(Output, Does.Contain("\nfound 4\n"));
    }

    [Test]
    public async Task Customers_with_one_tax_number_are_found_but_for_the_lowest_however_it_is_spelled()
    {
        var extract = Of(("C000006", "Ann", "049091850"), ("C000004", "Tom", "49091850"), ("C000005", "Sue", "49-091-850"), ("C000007", "Max", "35901981"));

        Assert.That(await FoundIn(extract, "same-tax-number"), Is.EqualTo(new[] { "C000005 C000004", "C000006 C000004" }));
    }

    [Test]
    public async Task Two_customers_with_one_text_or_one_number_that_fails_have_no_tax_number_in_common()
    {
        var extract = Of(("C000004", "Tom", "applied for"), ("C000005", "Sue", "applied for"), ("C000006", "Ann", "136410133"), ("C000007", "Max", "136410133"));

        Assert.That(await FoundIn(extract, "same-tax-number"), Is.Empty);
    }

    [Test]
    public async Task Customers_with_one_name_are_found_but_for_the_lowest_whatever_the_case_of_its_letters()
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson("C000004", "Zoë", "White");
        extract.AddPerson("C000005", "ZOË", "WHITE");
        extract.AddPerson("C000006", "zoë", "white");
        extract.AddPerson("C000007", "Zoë", " White");
        extract.AddPerson("C000008", "Tom", "Black")["displayName"] = null;
        extract.AddPerson("C000009", "Sue", "Black")["displayName"] = null;

        Assert.That(await FoundIn(extract, "same-name"), Is.EqualTo(new[] { "C000005 C000004", "C000006 C000004" }), "two spaces are another name, and no name is none");
    }

    [Test]
    public async Task A_customer_is_found_once_by_what_its_tax_number_is()
    {
        var extract = Of(("C000004", "Tom", null), ("C000005", "Sue", "49-091-850"), ("C000006", "Ann", "136410133"), ("C000007", "Max", "applied for C000007"), ("C000008", "Eve", "49098576"));
        extract.AddPerson("C000009", "Ben", "Grey");
        extract.AddIdentifier("C000009", "LA123", "Passport");

        var lines = await LinesOf(extract);

        Assert.That(Found(lines, "no-tax-number"), Is.EqualTo(new[] { "C000004", "C000009" }));
        Assert.That(Found(lines, "tax-number-spelled"), Is.EqualTo(new[] { "C000005" }));
        Assert.That(Found(lines, "tax-number-fails"), Is.EqualTo(new[] { "C000006" }));
        Assert.That(Found(lines, "tax-number-text"), Is.EqualTo(new[] { "C000007" }));
    }

    /// <summary>Each identifier of the type is looked at, and a customer has one line in a finding.</summary>
    [Test]
    public async Task A_customer_with_more_than_one_tax_number_is_found_by_each_and_once()
    {
        var extract = Of(("C000004", "Tom", "49-091-850"), ("C000005", "Sue", "49091850"));
        extract.AddIdentifier("C000004", "4909-1850");
        extract.AddIdentifier("C000004", "applied for");

        var lines = await LinesOf(extract);

        Assert.That(Found(lines, "tax-number-spelled"), Is.EqualTo(new[] { "C000004" }));
        Assert.That(Found(lines, "tax-number-text"), Is.EqualTo(new[] { "C000004" }));
        Assert.That(Found(lines, "same-tax-number"), Is.EqualTo(new[] { "C000005 C000004" }));
    }

    [Test]
    public async Task A_customer_with_no_active_account_is_found()
    {
        var extract = Of(("C000004", "Tom", null), ("C000005", "Sue", null), ("C000006", "Ann", null), ("C000007", "Max", null));
        extract.AddAccount("99-0001-0000037-000", "C000004", status: "closed");
        extract.AddAccount("99-0001-0000045-000", "C000005", status: "submitted.and.pending.approval");
        extract.AddAccount("99-0001-0000053-000", "C000007", status: "closed");
        extract.AddAccount("99-0001-0000053-001", "C000007");

        Assert.That(await FoundIn(extract, "no-account-in-use"), Is.EqualTo(new[] { "C000004", "C000005", "C000006" }));
    }

    /// <summary>An extract of these customers alone: their number, a name of their own, and a tax number or none.</summary>
    private static WrittenExtract Of(params (string Number, string Name, string? TaxNumber)[] customers)
    {
        var extract = WrittenExtract.Small().WithNobody();
        foreach (var (number, name, taxNumber) in customers)
        {
            extract.AddPerson(number, name, "Black", taxNumber);
        }

        return extract;
    }
}
