using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG2 R16: the findings of money: an account's balance against its transactions, its holds, and the accounts against the GL.</summary>
public sealed class MoneyFindingTests : ProfileFixture
{
    private const string Account = "99-0001-0000037-000";
    private const string Another = "99-0001-0000045-000";

    [Test]
    public async Task A_balance_below_zero_is_found_and_one_that_the_transactions_do_not_give()
    {
        var extract = OneAccount("-37.500000");
        extract.AddTransaction(Account, "deposit", "7970.950000");

        var lines = await LinesOf(extract);

        Assert.That(Found(lines, "balance-below-zero"), Is.EqualTo(new[] { $"{Account} -37.5" }));
        Assert.That(Found(lines, "balance-fraction"), Is.Empty);
        Assert.That(Found(lines, "balance-not-transactions"), Is.EqualTo(new[] { $"{Account} -37.5 7970.95" }));
    }

    [Test]
    public async Task A_balance_with_more_places_than_its_currency_is_found()
    {
        var extract = OneAccount("4919.204000");
        extract.AddTransaction(Account, "deposit", "4919.200000");

        var lines = await LinesOf(extract);

        Assert.That(Found(lines, "balance-below-zero"), Is.Empty);
        Assert.That(Found(lines, "balance-fraction"), Is.EqualTo(new[] { $"{Account} 4919.204" }));
        Assert.That(Found(lines, "balance-not-transactions"), Is.EqualTo(new[] { $"{Account} 4919.204 4919.2" }));
    }

    /// <summary>The places are the product's, and the zeros at the end of an amount are none of them.</summary>
    [Test]
    public async Task A_product_with_no_decimal_places_has_none_to_spare()
    {
        var extract = OneAccount("10.000000");
        extract.Product("SNZD")["decimalPlaces"] = 0;
        extract.AddAccount(Another, "C000004", balance: "10.500000");

        Assert.That(await FoundIn(extract, "balance-fraction"), Is.EqualTo(new[] { $"{Another} 10.5" }));
    }

    [Test]
    public async Task A_balance_that_only_the_transactions_contradict_is_found_by_that_alone()
    {
        var extract = OneAccount("100.000000");
        extract.AddTransaction(Account, "deposit", "90.000000");

        var lines = await LinesOf(extract);

        Assert.That(Found(lines, "balance-below-zero").Concat(Found(lines, "balance-fraction")), Is.Empty);
        Assert.That(Found(lines, "balance-not-transactions"), Is.EqualTo(new[] { $"{Account} 100 90" }));
    }

    /// <summary>70.82: neither a hold, nor its release, nor what was reversed moves money, and an entry of another type counts as nothing.</summary>
    [TestCase("70.820000")]
    [TestCase("570.820000", "570.82 70.82")]
    [TestCase(null, "0 70.82")]
    public async Task What_the_transactions_give_is_every_credit_less_every_debit_that_moves_money(string? balance, params string[] found)
    {
        var extract = OneAccount("0");
        extract.Account(Account)["accountBalance"] = balance;
        extract.AddTransaction(Account, "deposit", "100.000000");
        extract.AddTransaction(Account, "withdrawal", "30.000000");
        extract.AddTransaction(Account, "interestPosting", "1.000000");
        extract.AddTransaction(Account, "withholdTax", "0.180000");
        extract.AddTransaction(Account, "onHold", "20.000000")["released"] = false;
        extract.AddTransaction(Account, "onHold", "5.000000")["released"] = true;
        extract.AddTransaction(Account, "release", "5.000000");
        extract.AddTransaction(Account, "deposit", "500.000000")["reversed"] = true;
        extract.AddTransaction(Account, "deposit", "8.000000")["entryType"] = null;
        extract.AddTransaction(Account, "deposit", "9.000000")["entryType"] = "OTHER";

        Assert.That(await FoundIn(extract, "balance-not-transactions"), Is.EqualTo(found.Select(figures => $"{Account} {figures}")));
    }

    [TestCase("20.000000", false, false)]
    [TestCase("20.000000", true, false, "20 0")]
    [TestCase("20.000000", false, true, "20 0")]
    [TestCase("20.000000", null, false, "20 0")]
    [TestCase(null, null, false)]
    [TestCase(null, false, false, "0 20")]
    public async Task An_amount_on_hold_that_is_not_the_sum_of_the_holds_in_place_is_found(string? onHold, bool? released, bool reversed, params string[] found)
    {
        var extract = OneAccount("0");
        extract.Account(Account)["savingsAmountOnHold"] = onHold;
        if (released is not null)
        {
            var hold = extract.AddTransaction(Account, "onHold", "20.000000");
            (hold["released"], hold["reversed"]) = (released, reversed);
        }

        Assert.That(await FoundIn(extract, "on-hold-not-holds"), Is.EqualTo(found.Select(figures => $"{Account} {figures}")));
    }

    [Test]
    public async Task A_GL_account_is_found_when_the_accounts_under_it_do_not_add_up_to_it_in_any_state()
    {
        var extract = OneAccount("600.000000");
        extract.AddAccount(Another, "C000004", balance: "400.000000");
        extract.GlAccount("2010-NZD")["runningBalance"] = "1000.000000";
        extract.GlAccount("2010-USD")["runningBalance"] = null;
        Assert.That(await FoundIn(extract, "accounts-not-gl"), Is.Empty);

        extract.AddAccount("99-0001-0000053-000", "C000004", balance: "0.870000", status: "closed");
        File.Delete(ProfileFile);
        Assert.That(await FoundIn(extract, "accounts-not-gl"), Is.EqualTo(new[] { "2010-NZD 1000.87 1000" }));

        extract.GlAccount("2010-NZD")["runningBalance"] = "1000.870000";
        File.Delete(ProfileFile);
        Assert.That(await FoundIn(extract, "accounts-not-gl"), Is.Empty, "and 1010-NZD, which no product names as its control account, is never found");
    }

    /// <summary>One customer with one account of this balance, and GL accounts that hold nothing.</summary>
    private static WrittenExtract OneAccount(string balance)
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson("C000004", "David", "White");
        extract.AddAccount(Account, "C000004", balance: balance);
        return extract;
    }
}
