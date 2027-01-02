using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>
/// MG9 R7, R8 and R14: the balances of the GL accounts, the products that a package names, and what holds the accounts that are
/// brought to the legacy bank's GL.
/// </summary>
public sealed class PackagedGlTests : PackageFixture
{
    private const string GlBalances = "gl-balances.jsonl";
    private const string Products = "products.jsonl";

    /// <summary>MG2 R30: 2010 comes by its accounts, and a GL account that holds nothing has no record.</summary>
    [Test]
    public async Task Each_GL_account_that_holds_a_balance_and_has_no_accounts_brings_it()
    {
        var lines = await LinesOf(GlBalances, WrittenExtract.Small());

        Assert.That(lines, Is.EqualTo(new[]
        {
            """{"glAccountNumber":"1010-NZD","type":"asset","currency":"NZD","balance":"2049.5"}""",
            """{"glAccountNumber":"1010-USD","type":"asset","currency":"USD","balance":"500"}""",
            """{"glAccountNumber":"2030-NZD","type":"liability","currency":"NZD","balance":"0.47"}""",
            """{"glAccountNumber":"5010-NZD","type":"expense","currency":"NZD","balance":"2.66"}""",
        }));
    }

    [Test]
    public async Task A_balance_on_the_other_side_is_below_zero()
    {
        var extract = WrittenExtract.Small();
        extract.GlAccount("1010-NZD")["runningBalance"] = "-12.500000";
        extract.GlAccount("1010-USD")["runningBalance"] = null;

        Assert.That((await RecordsOf(GlBalances, extract)).Select(record => $"{record["glAccountNumber"]} {record["balance"]}"), Is.EqualTo(new[] { "1010-NZD -12.5", "2030-NZD 0.47", "5010-NZD 2.66" }));
    }

    [Test]
    public async Task What_the_closed_accounts_hold_is_a_liability_of_its_own()
    {
        var extract = WrittenExtract.Small();
        extract.AddAccount("99-0001-0000061-000", WrittenExtract.First, balance: "0.870000", status: "closed");
        extract.AddAccount("99-0001-0000061-001", WrittenExtract.First, balance: "9.980000", status: "closed");

        var lines = await LinesOf(GlBalances, Balanced(extract));

        Assert.That(lines, Has.Length.EqualTo(5));
        Assert.That(lines[3], Is.EqualTo("""{"glAccountNumber":"2040-NZD","type":"liability","currency":"NZD","balance":"10.85"}"""));
    }

    [Test]
    public async Task A_file_with_no_record_is_empty_and_is_there()
    {
        var extract = WrittenExtract.Small().WithNobody();
        foreach (var account in extract.Records["gl-accounts.jsonl"])
        {
            account["runningBalance"] = null;
        }

        foreach (var file in new[] { "accounts.jsonl", "customers.jsonl", GlBalances, Products })
        {
            if (Directory.Exists(Folder))
            {
                Directory.Delete(Folder, recursive: true);
            }

            Assert.That(await LinesOf(file, extract), Is.Empty, file);
        }
    }

    [Test]
    public async Task The_products_that_the_accounts_name_are_said_with_their_currency_and_the_rate_that_they_have_to_pay()
    {
        var extract = WrittenExtract.Small();
        extract.Product("SNZD")["nominalAnnualInterestRate"] = "4.380000";
        extract.Account(WrittenExtract.Plain)["nominalAnnualInterestRate"] = "4.380000";
        AddProduct(extract, "CNZD");
        AddProduct(extract, "CUSD", like: "SUSD");
        extract.AddAccount("99-0001-0000061-000", WrittenExtract.Entity, "CNZD");

        Assert.That(await LinesOf(Products, extract), Is.EqualTo(new[]
        {
            """{"productCode":"CNZD","currency":"NZD","rate":null}""",
            """{"productCode":"SNZD","currency":"NZD","rate":"4.38"}""",
            """{"productCode":"SNZD-OLD","currency":"NZD","rate":"3.65"}""",
            """{"productCode":"SUSD","currency":"USD","rate":"1.825"}""",
        }));
    }

    [Test]
    public async Task A_product_that_only_accounts_with_another_rate_came_from_is_not_named()
    {
        var extract = WrittenExtract.Small();
        extract.Product("SNZD")["nominalAnnualInterestRate"] = "4.380000";

        Assert.That((await RecordsOf(Products, extract)).Select(record => (string?)record["productCode"]), Is.EqualTo(new[] { "SNZD-OLD", "SUSD" }));
    }

    [TestCase("1900-NZD", "5.000000", "gl-account-unknown 1900-NZD 5")]
    [TestCase("2040-NZD", "5.000000", "gl-account-unknown 2040-NZD 5")]
    [TestCase("1010-AUD", "-5.000000", "gl-account-unknown 1010-AUD -5")]
    public async Task A_GL_account_with_a_balance_and_no_row_stops_the_transform(string code, string balance, string stop)
    {
        var extract = WrittenExtract.Small();
        var account = extract.GlAccount("1010-NZD").DeepClone().AsObject();
        (account["glCode"], account["runningBalance"], account["type"]) = (code, balance, "accountType.income");
        extract.Records["gl-accounts.jsonl"].Add(account);

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { stop }));

        account["runningBalance"] = "0.000000";
        Assert.That((await Brought(extract)).GlBalances, Has.Count.EqualTo(4), "one that holds nothing stops nothing");
    }

    [Test]
    public async Task A_GL_account_of_another_type_and_one_with_a_fraction_of_a_minor_unit_stop_the_transform()
    {
        var type = WrittenExtract.Small();
        type.GlAccount("2030-NZD")["type"] = "accountType.asset";
        Assert.That(await StopsOf(type), Is.EqualTo(new[] { "gl-type-not-as-mapped 2030-NZD accountType.asset" }));

        var fraction = WrittenExtract.Small();
        fraction.GlAccount("1010-NZD")["runningBalance"] = "100.005000";
        Assert.That(await StopsOf(fraction), Is.EqualTo(new[] { "gl-balance-not-money 1010-NZD 100.005" }));
    }

    /// <summary>MG2 R38: the migration transit account would not come to zero, and no rule would say why.</summary>
    [Test]
    public async Task Accounts_that_do_not_add_up_to_the_legacy_banks_GL_stop_the_transform()
    {
        var extract = WrittenExtract.Small();
        extract.Records["accounts.jsonl"].Remove(extract.Account(WrittenExtract.Plain));
        extract.Records["transactions.jsonl"].RemoveAll(transaction => (string?)transaction["account"] == WrittenExtract.Plain);

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { "accounts-not-gl 2010-NZD 1801.69 0 2051.69" }));
    }

    [Test]
    public async Task What_a_closed_account_holds_counts_with_the_accounts_that_are_brought()
    {
        var extract = WrittenExtract.Small();
        extract.AddAccount("99-0001-0000061-000", WrittenExtract.First, "SUSD", "0.870000", status: "closed");
        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { "accounts-not-gl 2010-USD 500 0.87 500" }));

        extract.GlAccount("2010-USD")["runningBalance"] = "500.870000";
        Assert.That((await Brought(extract)).GlBalances.Select(balance => balance.GlAccountNumber), Does.Contain("2040-USD"));

        extract.Records["gl-accounts.jsonl"].Remove(extract.GlAccount("2010-USD"));
        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { "accounts-not-gl 2010-USD 500 0.87 0" }), "a GL account that is not there holds nothing");
    }

    /// <summary>R7: the bank as a whole is looked at only when no account and no GL account has a stop. Every other stop is listed.</summary>
    [Test]
    public async Task Every_stop_of_the_records_is_listed_and_none_of_the_bank_beside_one_of_an_account()
    {
        var extract = WrittenExtract.Small();
        extract.Account(WrittenExtract.Plain)["status"] = "savingsAccountStatusType.rejected";
        extract.Account(WrittenExtract.Used)["subStatus"] = "SavingsAccountSubStatusEnum.dormant";
        extract.GlAccount("2030-NZD")["type"] = "accountType.asset";
        extract.Product("SNZD")["decimalPlaces"] = 3;
        extract.Customer(WrittenExtract.Entity)["legalForm"] = null;

        Assert.That(await StopsOf(extract), Is.EqualTo(new[]
        {
            $"block-unknown {WrittenExtract.Used} dormant", "gl-type-not-as-mapped 2030-NZD accountType.asset", "legal-form-unknown C000006",
            "product-not-as-mapped SNZD decimalPlaces", $"state-unknown {WrittenExtract.Plain} rejected",
        }));
    }

    [Test]
    public async Task The_bank_as_a_whole_is_looked_at_beside_a_stop_of_a_customer()
    {
        var extract = WrittenExtract.Small();
        extract.Customer(WrittenExtract.Entity)["legalForm"] = null;
        extract.GlAccount("2010-NZD")["runningBalance"] = "2051.700000";

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { "accounts-not-gl 2010-NZD 2051.69 0 2051.7", "legal-form-unknown C000006" }));
    }

    private static void AddProduct(WrittenExtract extract, string shortName, string like = "SNZD")
    {
        var product = extract.Product(like).DeepClone().AsObject();
        (product["shortName"], product["nominalAnnualInterestRate"], product["withHoldTax"], product["taxGroup"]) = (shortName, "0.000000", false, null);
        extract.Records["products.jsonl"].Add(product);
    }
}
