using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG9 R5 to R7, R10 and R12: the customers of a package, with their tax data, and the cleansing rules CR8 to CR11.</summary>
public sealed class PackagedCustomerTests : PackageFixture
{
    private const string Customers = "customers.jsonl";
    private const string Another = "99-0001-0000061-000";
    private const string AndAnother = "99-0001-0000061-001";

    /// <summary>The members in the order of their table, one record on a line, and the lines in ordinal order (R10 and R12).</summary>
    [Test]
    public async Task The_customers_of_the_small_extract_are_brought_each_with_its_tax_data()
    {
        var lines = await LinesOf(Customers, WrittenExtract.Small());

        Assert.That(lines, Is.EqualTo(new[]
        {
            """{"customerNumber":"C000004","kind":"person","name":"David White","taxData":{"taxNumber":"49091850","chosenRate":"17.5","exempt":false}}""",
            """{"customerNumber":"C000005","kind":"person","name":"Mary Brown","taxData":{"taxNumber":"35901981","chosenRate":"17.5","exempt":false}}""",
            """{"customerNumber":"C000006","kind":"organisation","name":"Demo Corporate 1 Limited","taxData":{"taxNumber":"49098576","chosenRate":null,"exempt":false}}""",
        }));
    }

    [Test]
    public async Task No_cleansing_rule_of_a_customer_holds_for_the_small_extract()
    {
        var brought = await Brought(WrittenExtract.Small());

        Assert.That(brought.Rules.Select(rule => rule.Id), Is.EqualTo(Enumerable.Range(1, 11).Select(number => $"CR{number}")));
        Assert.That(brought.Rules.SelectMany(rule => rule.Named), Is.Empty);
    }

    [TestCase("DAVID WHITE")]
    [TestCase("Zoë O'Neil")]
    [TestCase("David White ")]
    [TestCase("\"D\" \\ White")]
    public async Task A_name_is_brought_as_it_is(string name)
    {
        var extract = WrittenExtract.Small();
        extract.Customer(WrittenExtract.First)["displayName"] = name;

        var record = (await RecordsOf(Customers, extract))[0];

        Assert.That((string?)record["name"], Is.EqualTo(name));
        Assert.That(LinesOf(Customers)[0], Does.Not.Contain("\\u"), "a character is escaped only where JSON asks for it");
    }

    /// <summary>The longest name, counted in characters of Unicode as the new core counts them (CL2 R5).</summary>
    [Test]
    public async Task A_name_of_140_characters_is_brought()
    {
        var extract = WrittenExtract.Small();
        extract.Customer(WrittenExtract.First)["displayName"] = string.Concat(Enumerable.Repeat("😀", 140));

        Assert.That(await RecordsOf(Customers, extract), Has.Length.EqualTo(3));
    }

    [TestCase("49091850", "49091850")]
    [TestCase("049091850", "49091850")]
    [TestCase("136410132", "136410132")]
    [TestCase("49-091-850", "49091850", "C000005")]
    [TestCase("136-410-132", "136410132", "C000005")]
    public async Task A_tax_number_is_brought_as_its_digits_and_a_spelled_one_is_named_by_CR9(string key, string number, params string[] named)
    {
        var extract = WrittenExtract.Small();
        extract.TaxNumberOf(WrittenExtract.First)["documentKey"] = "10000009";
        extract.TaxNumberOf(WrittenExtract.Second)["documentKey"] = key;

        Assert.That(await NamedBy("CR9", extract), Is.EqualTo(named));
        Assert.That((string?)(await RecordsOf(Customers, extract))[1]["taxData"]!["taxNumber"], Is.EqualTo(number));
    }

    [TestCase(null, "none")]
    [TestCase("136410133", "fails")]
    [TestCase("136-410-133", "fails")]
    [TestCase("applied for C000007", "text")]
    public async Task A_customer_with_no_tax_number_that_is_read_or_spelled_has_no_tax_data_and_is_named_by_CR10(string? key, string word)
    {
        var extract = WrittenExtract.Small();
        extract.Records["identifiers.jsonl"].Remove(extract.TaxNumberOf(WrittenExtract.Second));
        if (key is not null)
        {
            extract.AddIdentifier(WrittenExtract.Second, key);
        }

        Assert.That(await NamedBy("CR10", extract), Is.EqualTo(new[] { $"C000005 {word}" }));
        Assert.That(await NamedBy("CR9", extract), Is.Empty);
        var record = (await RecordsOf(Customers, extract))[1];
        Assert.That(record.ContainsKey("taxData") && record["taxData"] is null, Is.True);
        Assert.That(File.ReadAllText(Path.Combine(Folder, Customers)), Does.Not.Contain(key ?? "applied"));
    }

    [Test]
    public async Task Customers_that_are_brought_with_one_tax_number_keep_it_and_are_named_by_CR11_with_the_others()
    {
        var extract = WrittenExtract.Small();
        extract.TaxNumberOf(WrittenExtract.Second)["documentKey"] = "49-091-850";
        Assert.That(await NamedBy("CR11", extract), Is.EqualTo(new[] { "C000004 C000005", "C000005 C000004" }));

        extract.TaxNumberOf(WrittenExtract.Entity)["documentKey"] = "049091850";
        Assert.That(await NamedBy("CR11", extract), Is.EqualTo(new[] { "C000004 C000005 C000006", "C000005 C000004 C000006", "C000006 C000004 C000005" }));
        Assert.That((await RecordsOf(Customers, extract)).Select(record => (string?)record["taxData"]!["taxNumber"]), Is.All.EqualTo("49091850"));
    }

    [Test]
    public async Task A_customer_that_is_left_out_shares_its_tax_number_with_nobody()
    {
        var extract = WrittenExtract.Small();
        extract.AddPerson("C000007", "David", "White", "49091850");

        Assert.That(await NamedBy("CR11", extract), Is.Empty);
        Assert.That(await NamedBy("CR8", extract), Is.EqualTo(new[] { "C000007 held" }));
    }

    /// <summary>MG2 R21: a customer is brought when one of its accounts is. CR8 comes before CR9, which does not see it (R6).</summary>
    [Test]
    public async Task A_customer_with_no_account_that_is_taken_on_is_left_out_and_named_by_CR8()
    {
        var extract = WrittenExtract.Small();
        extract.AddPerson("C000007", "Tom", "Black", "49-091-850");
        extract.AddAccount(Another, "C000007", status: "closed");
        extract.AddPerson("C000008", "Ann", "Green");
        extract.AddPerson("C000009", "Sue", "Grey", "applied for C000009");
        extract.AddPerson("C000010", "Max", "Grey", "10000009");
        extract.AddAccount("99-0001-0000088-000", "C000010", status: "closed");
        extract.AddAccount("99-0001-0000088-001", "C000010");

        var brought = await Brought(extract);

        Assert.That(brought.Customers.Select(customer => customer.Number), Is.EquivalentTo(new[] { "C000004", "C000005", "C000006", "C000010" }));
        Assert.That(brought.Rules[7].Named, Is.EqualTo(new[] { "C000007 held", "C000008 none", "C000009 held" }));
        Assert.That(brought.Rules[8].Named.Concat(brought.Rules[9].Named), Is.Empty);
    }

    [TestCase("externalId", "C100001", "customer-number-issued C100001")]
    [TestCase("externalId", "X1", "customer-number-unread X1")]
    [TestCase("externalId", "X 1", "customer-number-unread X\\u00201")]
    [TestCase("status", "clientStatusType.closed", "customer-not-active C000005")]
    [TestCase("legalForm", null, "legal-form-unknown C000005")]
    [TestCase("legalForm", "legalFormType.trust", "legal-form-unknown C000005")]
    [TestCase("displayName", null, "name-not-taken C000005")]
    [TestCase("displayName", "", "name-not-taken C000005")]
    [TestCase("displayName", "Mary\tBrown", "name-not-taken C000005")]
    [TestCase("displayName", "141", "name-not-taken C000005")]
    [TestCase("closedOnDate", "2026-12-01", "customer-closed C000005")]
    public async Task A_customer_that_is_brought_and_has_a_value_with_no_row_stops_the_transform(string member, string? value, string stop)
    {
        var extract = WrittenExtract.Small();
        SetOfSecond(extract, member, value == "141" ? new string('M', 141) : value);

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { stop }));
    }

    [TestCase("status", "clientStatusType.closed")]
    [TestCase("legalForm", null)]
    [TestCase("displayName", "")]
    [TestCase("closedOnDate", "2026-12-01")]
    public async Task A_customer_that_is_left_out_with_the_same_fault_stops_nothing(string member, string? value)
    {
        var extract = WrittenExtract.Small();
        extract.AddPerson("C000007", "Tom", "Black")[member] = value;
        extract.AddIdentifier("C000007", "LA123", "Passport");

        Assert.That(await NamedBy("CR8", extract), Is.EqualTo(new[] { "C000007 none" }));
    }

    [Test]
    public async Task An_identifier_of_another_type_and_one_that_is_not_active_stop_the_transform_and_so_do_two_tax_numbers()
    {
        var passport = WrittenExtract.Small();
        passport.AddIdentifier(WrittenExtract.Second, "LA123", "Passport");
        Assert.That(await StopsOf(passport), Is.EqualTo(new[] { "identifier-type-unknown C000005" }));

        var inactive = WrittenExtract.Small();
        inactive.TaxNumberOf(WrittenExtract.Second)["status"] = "clientIdentifierStatusType.inactive";
        Assert.That(await StopsOf(inactive), Is.EqualTo(new[] { "identifier-not-active C000005" }));

        var two = WrittenExtract.Small();
        two.AddIdentifier(WrittenExtract.Second, "10000009");
        Assert.That(await StopsOf(two), Is.EqualTo(new[] { "two-tax-numbers C000005" }));
    }

    [Test]
    public async Task A_person_with_tax_data_whose_chosen_rate_cannot_be_read_stops_the_transform()
    {
        var other = WrittenExtract.Small();
        other.Records["taxes.jsonl"][1]["percentage"] = "10.500000";
        Assert.That(await StopsOf(other), Is.EqualTo(new[] { "chosen-rate-unread C000004" }), "two accounts on two groups at two percentages");

        other.Records["taxes.jsonl"][0]["percentage"] = "10.500000";
        Assert.That(await StopsOf(other), Is.EqualTo(new[] { "chosen-rate-unread C000004", "chosen-rate-unread C000005" }), "another percentage");

        var none = WrittenExtract.Small();
        none.WithholdsNothing(WrittenExtract.Plain);
        Assert.That(await StopsOf(none), Is.EqualTo(new[] { "chosen-rate-unread C000005" }), "none of its accounts withholds");

        var two = WrittenExtract.Small();
        two.Records["taxes.jsonl"].Add(two.Records["taxes.jsonl"][1].DeepClone().AsObject());
        Assert.That(await StopsOf(two), Is.EqualTo(new[] { "chosen-rate-unread C000004" }), "a group with two components");
    }

    [Test]
    public async Task An_organisation_and_a_person_with_no_tax_data_need_no_chosen_rate()
    {
        var extract = WrittenExtract.Small();
        extract.WithholdsNothing(WrittenExtract.Plain);
        extract.TaxNumberOf(WrittenExtract.Second)["documentKey"] = "applied for C000005";

        Assert.That((await Brought(extract)).Customers, Has.Count.EqualTo(3));
    }

    /// <summary>
    /// MG2 R23: in the new core the tax is the customer's. Of a person from some of whose accounts nothing was withheld, it would begin to withhold from those.
    /// </summary>
    [TestCase("49091850")]
    [TestCase(null)]
    public async Task A_person_from_one_of_whose_accounts_nothing_was_withheld_and_from_another_was_stops_the_transform(string? taxNumber)
    {
        var extract = WrittenExtract.Small();
        extract.Records["identifiers.jsonl"].RemoveAll(identifier => taxNumber is null && (string?)identifier["client"] == WrittenExtract.First);
        extract.WithholdsNothing(WrittenExtract.Dollars);

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { "withholding-mixed C000004" }));

        extract.Account(WrittenExtract.Dollars)["status"] = "savingsAccountStatusType.closed";
        Assert.That((await Brought(extract)).Customers, Has.Count.EqualTo(3), "an account that is left out says nothing");
    }

    /// <summary>MG2 R23: no chosen rate is brought for an organisation, so the new core would withhold at a rate that the legacy bank did not.</summary>
    [Test]
    public async Task An_organisation_from_which_the_legacy_bank_withheld_stops_the_transform()
    {
        var extract = WrittenExtract.Small();
        (extract.Account(WrittenExtract.Corporate)["withHoldTax"], extract.Account(WrittenExtract.Corporate)["taxGroup"]) = (true, "Withholding tax (NZD)");

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { "withholding-of-organisation C000006" }));
    }

    [Test]
    public async Task Every_stop_is_listed_with_no_name_and_no_key_of_an_identifier()
    {
        var extract = WrittenExtract.Small();
        extract.AddPerson("C000123", "Zoë", "O'Neil", "applied for C000123");
        extract.Customer("C000123")["displayName"] = "Zoë O'Neil\t";
        extract.Customer("C000123")["status"] = "clientStatusType.pending";
        extract.AddAccount(Another, "C000123");
        extract.AddPerson("X1", "Tom", "Black", "49-091-850");
        extract.AddAccount(AndAnother, "X1");
        extract.Customer(WrittenExtract.Entity)["legalForm"] = null;

        Assert.That(await StopsOf(extract), Is.EqualTo(new[]
        {
            "customer-not-active C000123", "customer-number-unread X1", "legal-form-unknown C000006", "name-not-taken C000123",
        }));
        Assert.That(Error, Does.Not.Contain("Zo").And.Not.Contain("Neil").And.Not.Contain("applied").And.Not.Contain("091"));
    }

    [Test]
    public async Task The_folder_that_is_made_and_its_files_are_for_their_owner_alone()
    {
        await LinesOf(Customers, WrittenExtract.Small());

        if (!OperatingSystem.IsWindows())
        {
            Assert.That(File.GetUnixFileMode(Folder), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));
            Assert.That(Directory.EnumerateFiles(Folder).Select(File.GetUnixFileMode).Distinct(), Is.EqualTo(new[] { UnixFileMode.UserRead | UnixFileMode.UserWrite }));
        }
    }

    /// <summary>Changes the second customer, by its number too, which its account and its identifier name.</summary>
    private static void SetOfSecond(WrittenExtract extract, string member, string? value)
    {
        extract.Customer(WrittenExtract.Second)[member] = value;
        if (member == "externalId")
        {
            extract.Account(WrittenExtract.Plain)["client"] = value;
            extract.TaxNumberOf(WrittenExtract.Second)["client"] = value;
        }
    }
}
