using System.Text.Json.Nodes;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Migration.Domain;
using MyBank.Migration.Packages;
using MyBank.Migration.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>MG5 R7: a package in the core's own words, and its records held to each other.</summary>
public sealed class PackageReadingTests : PackageFixture
{
    private const string Accounts = "accounts.jsonl";
    private const string Customers = "customers.jsonl";
    private const string GlBalances = "gl-balances.jsonl";
    private const string Products = "products.jsonl";

    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public async Task The_small_package_is_read_in_the_types_of_the_core()
    {
        var package = await Read(SmallPackage.Write());

        Assert.That((package.Name, package.Batch, package.AsAt, package.LoadedOn), Is.EqualTo((WrittenPackage.NameOf(Folder), BatchNumber.Of(1), BusinessDate.Of(2026, 12, 5), BusinessDate.Of(2026, 12, 6))));
        Assert.That((package.Extract, package.ControlReport, package.Totals.TaxNumbersHeld, package.Cleansing["CR5"].Named.Count), Is.EqualTo((new string('e', 64), new string('c', 64), 7, 5)));
        Assert.That((package.Customers.Count, package.Accounts.Count, package.GlBalances.Count, package.Products.Count), Is.EqualTo((6, 10, 6, 2)));

        Assert.That(package.Customers[2], Is.EqualTo(new PackageCustomer(
            new CustomerToTakeOn(CustomerNumber.Of("C000003"), new CustomerContent(CustomerKind.Person, CustomerName.Of("Zoë O'Neil"))),
            new TaxData(TaxNumber.Of("49098576"), TaxRate.Of(33m), Exempt: false))));
        Assert.That(package.Customers[4].TaxData, Is.EqualTo(new TaxData(TaxNumber.Of("81492026"), null, Exempt: true)));
        Assert.That(package.Customers[5].TaxData, Is.Null);

        var (used, interest) = (package.Accounts[0].Account, package.Accounts[0].OpeningAccruedInterest);
        Assert.That(
            (used.Number, used.Customer, used.Product, used.FirstOpenedOn, used.UnusedSince, used.Balance, used.Freeze),
            Is.EqualTo((AccountNumber.Of(SmallPackage.Used), CustomerNumber.Of("C000001"), ProductCode.Of("SNZD-OLD"), BusinessDate.Of(2026, 11, 1), BusinessDate.Of(2026, 11, 10), Money.Of(801.69m, Nzd), (AccountFreezeToTakeOn?)null)));
        Assert.That(used.Holds.Select(hold => (hold.Money, hold.Reason.ToString())), Is.EqualTo(new[] { (Money.Of(25m, Nzd), "Taken on: hold of 2026-12-03"), (Money.Of(10.50m, Nzd), "Taken on: hold of 2026-12-04") }));
        Assert.That(interest, Is.EqualTo(UnroundedAmount.FromCalculation(1.23456789m, Nzd)));
        Assert.That(package.Accounts[5].Account.Freeze?.Blocks, Is.EqualTo(FreezeBlocks.AllActivity));

        Assert.That(package.GlBalances[0], Is.EqualTo(new PackageGlBalance(GlAccountNumber.Of("1010-NZD"), GlAccountType.Asset, Money.Of(122093.29m, Nzd))));
        Assert.That(package.Products[0], Is.EqualTo(new PackageProduct(ProductCode.Of("SNZD-OLD"), Nzd, AnnualRate.Of(3.65m))));
    }

    [Test]
    public async Task Each_type_of_a_GL_account_is_read_and_a_product_may_name_no_rate()
    {
        var small = SmallPackage.Write();
        small.Product("SUSD")["rate"] = null;
        small.AddGlBalance("3010-NZD", "equity", "NZD", "-1");
        small.AddGlBalance("4010-NZD", "income", "NZD", "0.01");

        var package = await Read(small);

        Assert.That(
            package.GlBalances.Select(balance => balance.Type).Distinct(),
            Is.EquivalentTo(new[] { GlAccountType.Asset, GlAccountType.Liability, GlAccountType.Equity, GlAccountType.Income, GlAccountType.Expense }));
        Assert.That(package.Products[1].Rate, Is.Null);
    }

    private static IEnumerable<TestCaseData> ValuesThatTheCoreHasNoTypeFor()
    {
        yield return Of("a batch number of 0", "control.json, line 1, batchNumber:", small => small.BatchNumber = 0);
        yield return Of("a batch number of 1000000", "control.json, line 1, batchNumber:", small => small.BatchNumber = 1_000_000);

        yield return Of("a customer number that is none", $"{Customers}, line 7, customerNumber:", small => small.AddCustomer("X000009", "person", "Someone Else"));
        yield return Of("a customer number of the core's range", $"{Customers}, line 7, customerNumber:", small => small.AddCustomer("C100001", "person", "Someone Else"));
        yield return Of("a kind that is none", $"{Customers}, line 1, kind:", small => small.Customer(SmallPackage.Person)["kind"] = "trust");
        yield return Of("a name of 141 characters", $"{Customers}, line 1, name:", small => small.Customer(SmallPackage.Person)["name"] = new string('n', 141));
        yield return Of("a tax number that fails", $"{Customers}, line 1, taxData.taxNumber:", small => small.Customer(SmallPackage.Person)["taxData"]!["taxNumber"] = "136410133");
        yield return Of("a rate with three places", $"{Customers}, line 1, taxData.chosenRate:", small => small.Customer(SmallPackage.Person)["taxData"]!["chosenRate"] = "17.505");
        yield return Of("a person at 28", $"{Customers}, line 1, taxData:", small => small.Customer(SmallPackage.Person)["taxData"]!["chosenRate"] = "28");

        yield return Of("a check digit that is wrong", $"{Accounts}, line 11, accountNumber:", small => small.AddAccount("99-0001-0000062-000", SmallPackage.Person, "SUSD", "0"));
        yield return Of("one of the rule's own serials", $"{Accounts}, line 11, accountNumber:", small => small.AddAccount(OfTheCore, SmallPackage.Person, "SUSD", "0"));
        yield return Of("a currency that is none", $"{Accounts}, line 1, currency:", small => small.Account(SmallPackage.Used)["currency"] = "XXX");
        yield return Of("a balance below zero", $"{Accounts}, line 1, balance:", small => small.Account(SmallPackage.Used)["balance"] = "-1");
        yield return Of("a balance finer than a cent", $"{Accounts}, line 1, balance:", small => small.Account(SmallPackage.Used)["balance"] = "10.005");
        yield return Of("a balance of 16 digits", $"{Accounts}, line 1, balance:", small => small.Account(SmallPackage.Used)["balance"] = "1000000000000000");
        yield return Of("interest with nine places", $"{Accounts}, line 1, openingAccruedInterest:", small => small.Account(SmallPackage.Used)["openingAccruedInterest"] = "1.234567891");
        yield return Of("interest below zero", $"{Accounts}, line 1, openingAccruedInterest:", small => small.Account(SmallPackage.Used)["openingAccruedInterest"] = "-0.01");
        yield return Of("interest of 16 digits", $"{Accounts}, line 1, openingAccruedInterest:", small => small.Account(SmallPackage.Used)["openingAccruedInterest"] = "1000000000000000");
        yield return Of("a hold of zero", $"{Accounts}, line 1, holds[1].amount:", small => small.Account(SmallPackage.Used)["holds"]![1]!["amount"] = "0");
        yield return Of("a hold with no reason", $"{Accounts}, line 1, holds[0].statedReason:", small => small.Account(SmallPackage.Used)["holds"]![0]!["statedReason"] = string.Empty);
        yield return Of("a freeze that blocks credits", $"{Accounts}, line 5, freeze.blocks:", small => small.Account(SmallPackage.FrozenForDebits)["freeze"]!["blocks"] = "credits");
        yield return Of("a freeze with no reason", $"{Accounts}, line 5, freeze.statedReason:", small => small.Account(SmallPackage.FrozenForDebits)["freeze"]!["statedReason"] = string.Empty);

        yield return Of("a GL account number that is none", $"{GlBalances}, line 7, glAccountNumber:", small => small.AddGlBalance("9010 nzd", "asset", "NZD", "1"));
        yield return Of("a GL account type that is none", $"{GlBalances}, line 1, type:", small => small.GlBalance("1010-NZD")["type"] = "memo");
        yield return Of("a GL balance of zero", $"{GlBalances}, line 1, balance:", small => small.GlBalance("1010-NZD")["balance"] = "0");
        yield return Of("a GL balance in no currency", $"{GlBalances}, line 1, currency:", small => small.GlBalance("1010-NZD")["currency"] = "XXX");

        yield return Of("a product code that is none", $"{Products}, line 3, productCode:", small => small.AddProduct("snzd", "NZD", null));
        yield return Of("a rate above 100", $"{Products}, line 1, rate:", small => small.Product("SNZD-OLD")["rate"] = "100.01");
    }

    private static IEnumerable<TestCaseData> RecordsThatDoNotGoTogether()
    {
        yield return Of("a customer that is not brought", $"{Accounts}, line 1, customerNumber:", small => small.Account(SmallPackage.Used)["customerNumber"] = "C000099");
        yield return Of("a product code that is not brought", $"{Accounts}, line 1, productCode:", small => small.Account(SmallPackage.Used)["productCode"] = "SNZD");
        yield return Of("another currency than its product's", $"{Accounts}, line 1, currency:", small => small.Account(SmallPackage.Used)["currency"] = "USD");
        yield return Of("a product code that no account names", $"{Products}, line 1, productCode:", small => small.AddProduct("CNZD", "NZD", null));
        yield return Of("holds above the balance", $"{Accounts}, line 1, holds:", small => small.Account(SmallPackage.Used)["holds"]![0]!["amount"] = "791.2");
        yield return Of("5001 holds", $"{Accounts}, line 1, holds:", small => small.Account(SmallPackage.Used)["holds"] = Holds(5_001));
        yield return Of("a first opening day after the day as at", $"{Accounts}, line 1, firstOpenedOn:", small => small.Account(SmallPackage.Used)["firstOpenedOn"] = "2026-12-06");
        yield return Of("an unused day after the day as at", $"{Accounts}, line 1, unusedSince:", small => small.Account(SmallPackage.Used)["unusedSince"] = "2026-12-06");
    }

    /// <summary>The message names the file, the line and the member, and holds nothing of the customer that it is about.</summary>
    [TestCaseSource(nameof(ValuesThatTheCoreHasNoTypeFor))]
    [TestCaseSource(nameof(RecordsThatDoNotGoTogether))]
    public async Task What_the_core_would_refuse_is_refused_before_a_page_is_asked_for(Action<WrittenPackage> change, string starts)
    {
        var small = SmallPackage.Write();
        change(small);
        small.Write(Folder);

        var message = await RefusalOf(() => Reading().Read(Folder, CancellationToken.None));

        Assert.That(message, Does.StartWith(starts));
        foreach (var held in new[] { "David White", "49091850", "136410133", "Someone Else", new string('n', 141) })
        {
            Assert.That(message, Does.Not.Contain(held));
        }
    }

    [Test]
    public async Task Five_thousand_holds_of_the_whole_balance_are_read()
    {
        var small = SmallPackage.Write();
        (small.Account(SmallPackage.Used)["balance"], small.Account(SmallPackage.Used)["holds"]) = ("50", Holds(5_000));

        Assert.That((await Read(small)).Accounts[0].Account.Holds, Has.Count.EqualTo(5_000));
    }

    private static string OfTheCore => ((IssuedAccountNumber.Issued)NewZealandAccountNumberRule.OfTheNewCore.Issue(0)).Number.Value;

    /// <summary>So many holds, of 0.01 each.</summary>
    private static JsonArray Holds(int count) => new([.. Enumerable.Range(0, count).Select(_ => new JsonObject { ["amount"] = "0.01", ["statedReason"] = "Taken on" })]);

    private static TestCaseData Of(string name, string starts, Action<WrittenPackage> change) => new TestCaseData(change, starts).SetArgDisplayNames(name);

    private static PackageReading Reading() => new(NewZealandAccountNumberRule.OfTheNewCore, new NewZealandTaxRule());

    private async Task<Package> Read(WrittenPackage written)
    {
        written.Write(Folder);
        Package? read = null;
        Assert.That(async () => read = await Reading().Read(Folder, CancellationToken.None), Throws.Nothing);
        return read!;
    }
}
