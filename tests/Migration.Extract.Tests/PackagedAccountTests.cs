using MyBank.Migration.Extract.Domain;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>
/// MG9 R5 to R8 and R13: the accounts of a package: which are taken on, under which product, with which balance, which interest
/// and which two days, and the cleansing rules CR1 to CR5 and CR7.
/// </summary>
public sealed class PackagedAccountTests : PackageFixture
{
    private const string Accounts = "accounts.jsonl";
    private const string Account = "99-0001-0000037-000";
    private const string Another = "99-0001-0000045-000";
    private const string Third = "99-0001-0000053-000";

    [Test]
    public async Task The_four_accounts_of_the_small_extract_are_taken_on()
    {
        var records = await RecordsOf(Accounts, WrittenExtract.Small());

        Assert.That(
            records.Select(record => string.Join(' ', new[] { "accountNumber", "customerNumber", "productCode", "currency", "firstOpenedOn", "unusedSince", "balance", "openingAccruedInterest" }.Select(member => (string?)record[member]))),
            Is.EqualTo(new[]
            {
                "99-0001-0000037-000 C000004 SNZD NZD 2026-11-01 2026-11-10 801.69 0",
                "99-0001-0000037-001 C000004 SUSD USD 2026-11-01 2026-11-03 500 0",
                "99-0001-0000045-000 C000005 SNZD NZD 2026-11-01 2026-11-04 250 0",
                "99-0001-0000053-000 C000006 SNZD NZD 2026-11-01 2026-11-05 1000 0",
            }));
    }

    /// <summary>MG2 R21: every account is brought or named by a rule that leaves it out.</summary>
    [Test]
    public async Task A_closed_and_a_pending_account_are_left_out_each_by_its_rule()
    {
        var extract = WrittenExtract.Small();
        extract.AddAccount("99-0001-0000061-000", WrittenExtract.First, status: "closed");
        extract.AddAccount("99-0001-0000061-001", WrittenExtract.First, status: "closed")["interestNotPosted"] = "1.530000";
        extract.AddAccount("99-0001-0000061-002", WrittenExtract.First, balance: "0.870000", status: "closed");
        extract.AddAccount("99-0001-0000061-003", WrittenExtract.First, balance: "0.100000", status: "closed")["interestNotPosted"] = "0.200000";
        extract.AddAccount("99-0001-0000061-004", WrittenExtract.First, status: "submitted.and.pending.approval");

        var brought = await Brought(Balanced(extract));

        Assert.That(brought.Accounts, Has.Count.EqualTo(4));
        Assert.That(brought.Rules[0].Named, Is.EqualTo(new[] { "99-0001-0000061-000 NZD" }));
        Assert.That(brought.Rules[1].Named.Select(Key), Is.EqualTo(new[] { "99-0001-0000061-001", "99-0001-0000061-003" }));
        Assert.That(brought.Rules[2].Named.Select(Key), Is.EqualTo(new[] { "99-0001-0000061-002", "99-0001-0000061-003" }));
        Assert.That(brought.Rules[3].Named, Is.EqualTo(new[] { "99-0001-0000061-004 NZD" }));
    }

    [Test]
    public async Task CR2_names_the_figure_of_interest_and_its_date_and_adds_the_figures_up_by_currency()
    {
        var extract = WrittenExtract.Small();
        var dated = extract.AddAccount("99-0001-0000061-000", WrittenExtract.First, status: "closed");
        (dated["interestNotPosted"], dated["lastInterestCalculationDate"]) = ("1.530000", "2026-11-26");
        extract.AddAccount("99-0001-0000061-001", WrittenExtract.First, status: "closed")["interestNotPosted"] = "0.470000";

        var rule = (await Brought(extract)).Rules[1];

        Assert.That(rule.Named, Is.EqualTo(new[] { "99-0001-0000061-000 NZD 1.53 2026-11-26", "99-0001-0000061-001 NZD 0.47 none" }));
        Assert.That(rule.Sums, Is.EqualTo(new[] { ("NZD", 2m), ("USD", 0m) }));
    }

    [Test]
    public async Task CR3_names_the_customer_and_the_balance_and_adds_the_balances_up_by_currency()
    {
        var extract = WrittenExtract.Small();
        extract.AddAccount("99-0001-0000061-000", WrittenExtract.First, balance: "0.870000", status: "closed");
        extract.AddAccount("99-0001-0000061-001", WrittenExtract.Second, balance: "9.980000", status: "closed");
        extract.AddAccount("99-0001-0000061-002", WrittenExtract.Second, "SUSD", "3.000000", status: "closed");

        var rule = (await Brought(Balanced(extract))).Rules[2];

        Assert.That(rule.Named, Is.EqualTo(new[] { "99-0001-0000061-000 C000004 NZD 0.87", "99-0001-0000061-001 C000005 NZD 9.98", "99-0001-0000061-002 C000005 USD 3" }));
        Assert.That(rule.Sums, Is.EqualTo(new[] { ("NZD", 10.85m), ("USD", 3m) }));
    }

    [Test]
    public async Task Only_a_rule_that_moves_money_has_sums()
    {
        var rules = (await Brought(WrittenExtract.Small())).Rules;

        Assert.That(rules.Where(rule => rule.Sums.Count > 0).Select(rule => rule.Id), Is.EqualTo(new[] { "CR2", "CR3", "CR7" }));
        Assert.That(rules.SelectMany(rule => rule.Sums).Select(sum => sum.Amount), Is.All.Zero);
    }

    /// <summary>MG2 R25: a rate is the account's own in the legacy bank, and the product's in the new core.</summary>
    [Test]
    public async Task An_account_whose_rate_is_not_its_products_is_taken_on_under_the_product_of_its_rate()
    {
        var extract = WrittenExtract.Small();
        extract.Product("SNZD")["nominalAnnualInterestRate"] = "4.380000";
        extract.Account(WrittenExtract.Plain)["nominalAnnualInterestRate"] = "4.38";

        var brought = await Brought(extract);

        Assert.That(
            brought.Accounts.OrderBy(account => account.Number, StringComparer.Ordinal).Select(account => $"{account.Number} {account.ProductCode} {account.Currency}"),
            Is.EqualTo(new[] { "99-0001-0000037-000 SNZD-OLD NZD", "99-0001-0000037-001 SUSD USD", "99-0001-0000045-000 SNZD NZD", "99-0001-0000053-000 SNZD-OLD NZD" }));
        Assert.That(brought.Rules[4].Named, Is.EqualTo(new[] { "99-0001-0000037-000 3.65 4.38 SNZD SNZD-OLD", "99-0001-0000053-000 3.65 4.38 SNZD SNZD-OLD" }));
    }

    [TestCase("CNZD", "SNZD")]
    [TestCase("CUSD", "SUSD")]
    public async Task An_account_on_a_corporate_product_keeps_the_code(string shortName, string like)
    {
        var extract = Corporate(WrittenExtract.Small(), shortName, like);
        extract.AddAccount("99-0001-0000061-000", WrittenExtract.Entity, shortName);

        Assert.That((await Brought(extract)).Accounts.Single(account => account.Number == "99-0001-0000061-000").ProductCode, Is.EqualTo(shortName));
    }

    /// <summary>R6: CR1 to CR4 come first, so an account that is left out is in no line of CR5.</summary>
    [Test]
    public async Task A_closed_account_with_another_rate_is_named_by_CR1_and_not_by_CR5()
    {
        var extract = WrittenExtract.Small();
        extract.AddAccount("99-0001-0000061-000", WrittenExtract.First, status: "closed")["nominalAnnualInterestRate"] = "4.380000";

        var rules = (await Brought(extract)).Rules;

        Assert.That(rules[0].Named, Is.EqualTo(new[] { "99-0001-0000061-000 NZD" }));
        Assert.That(rules[4].Named, Is.Empty);
    }

    [TestCase("7970.950000", "7970.95")]
    [TestCase("250000.000000", "250000")]
    [TestCase("0.000000", "0")]
    [TestCase("0.10", "0.1")]
    public async Task A_balance_that_the_transactions_give_is_brought_as_it_is(string balance, string brought)
    {
        var extract = OneAccount(balance, balance);

        Assert.That((string?)(await RecordsOf(Accounts, extract))[0]["balance"], Is.EqualTo(brought));
        Assert.That(await NamedBy("CR7", extract), Is.Empty);
    }

    [Test]
    public async Task A_balance_that_the_transactions_do_not_give_is_taken_from_them_and_named_by_CR7()
    {
        var extract = OneAccount("-37.500000", "7970.950000");
        extract.AddAccount(Another, WrittenExtract.First, balance: "4919.204000");
        extract.AddTransaction(Another, "deposit", "4919.200000");
        extract.AddAccount(Third, WrittenExtract.First, "SUSD", null!);
        extract.Account(Third)["accountBalance"] = null;
        extract.AddTransaction(Third, "deposit", "5.000000");

        var brought = await Brought(Balanced(extract));

        Assert.That(brought.Accounts.OrderBy(account => account.Number, StringComparer.Ordinal).Select(account => account.Balance), Is.EqualTo(new[] { 7970.95m, 4919.2m, 5m }));
        Assert.That(brought.Rules[6].Named, Is.EqualTo(new[] { $"{Account} NZD -37.5 7970.95 8008.45", $"{Another} NZD 4919.204 4919.2 -0.004", $"{Third} USD 0 5 5" }));
        Assert.That(brought.Rules[6].Sums, Is.EqualTo(new[] { ("NZD", 8008.446m), ("USD", 5m) }));
    }

    [Test]
    public async Task The_interest_and_the_two_days_are_brought_as_the_extract_has_them()
    {
        var extract = WrittenExtract.Small();
        var account = extract.Account(WrittenExtract.Plain);
        (account["interestNotPosted"], account["lastInterestCalculationDate"]) = ("0.800000", "2026-12-05");
        (account["activatedOnDate"], account["lastActiveTransactionDate"]) = ("2025-03-22", "2025-04-01");
        extract.Records["transactions.jsonl"].Single(transaction => (string?)transaction["account"] == WrittenExtract.Plain)["date"] = "2025-04-01";
        extract.Account(WrittenExtract.Corporate)["interestNotPosted"] = null;

        var records = await RecordsOf(Accounts, extract);

        Assert.That((string?)records[2]["openingAccruedInterest"], Is.EqualTo("0.8"));
        Assert.That(((string?)records[2]["firstOpenedOn"], (string?)records[2]["unusedSince"]), Is.EqualTo(("2025-03-22", "2025-04-01")));
        Assert.That((string?)records[3]["openingAccruedInterest"], Is.EqualTo("0"));
    }

    [TestCase("externalId", "99-0001-0000038-000", "account-number-unread 99-0001-0000038-000")]
    [TestCase("externalId", "99-0001-0500007-000", "account-number-issued 99-0001-0500007-000")]
    [TestCase("status", "savingsAccountStatusType.rejected", "state-unknown 99-0001-0000037-000 rejected")]
    [TestCase("currency", "USD", "currency-not-products 99-0001-0000037-000")]
    [TestCase("nominalAnnualInterestRate", "4.380000", "product-unknown 99-0001-0000037-000 SNZD 4.38")]
    [TestCase("allowOverdraft", "true", "overdraft-allowed 99-0001-0000037-000")]
    [TestCase("activatedOnDate", null, "opened-on-unread 99-0001-0000037-000")]
    [TestCase("activatedOnDate", "2026-12-06", "opened-on-unread 99-0001-0000037-000")]
    [TestCase("lastActiveTransactionDate", null, "last-use-unread 99-0001-0000037-000")]
    [TestCase("lastActiveTransactionDate", "2026-12-06", "last-use-unread 99-0001-0000037-000")]
    [TestCase("interestNotPosted", "0.010000", "interest-not-as-at 99-0001-0000037-000 none")]
    [TestCase("lastInterestCalculationDate", "2026-12-01", "interest-not-as-at 99-0001-0000037-000 2026-12-01")]
    public async Task An_account_with_a_value_with_no_row_stops_the_transform(string member, string? value, string stop)
    {
        var extract = OneAccount("100.000000", "100.000000");
        extract.Account(Account)[member] = value == "true" ? true : value;
        if (member == "externalId")
        {
            extract.Records["transactions.jsonl"][0]["account"] = value;
        }

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { stop }));
    }

    /// <summary>MG2 R29: the day is a column of the account's, and its transactions say another.</summary>
    [Test]
    public async Task An_account_whose_last_use_is_not_what_its_transactions_give_stops_the_transform()
    {
        var later = OneAccount("100.000000", "100.000000");
        later.Account(Account)["lastActiveTransactionDate"] = "2026-11-03";
        Assert.That(await StopsOf(later), Is.EqualTo(new[] { $"last-use-not-transactions {Account} 2026-11-03 2026-11-02" }));

        later.AddTransaction(Account, "withdrawal", "0.010000", "2026-11-03")["reversed"] = true;
        Assert.That(await StopsOf(later), Is.EqualTo(new[] { $"last-use-not-transactions {Account} 2026-11-03 2026-11-02" }), "what was undone is no use");

        var closed = OneAccount("100.000000", "100.000000");
        closed.AddAccount(Another, WrittenExtract.First, lastUsed: "2026-11-10", status: "closed");
        Assert.That((await Brought(closed)).Accounts, Has.Count.EqualTo(1), "an account that is left out brings no day");
    }

    [Test]
    public async Task A_figure_of_interest_below_zero_stops_the_transform()
    {
        var extract = OneAccount("100.000000", "100.000000");
        (extract.Account(Account)["interestNotPosted"], extract.Account(Account)["lastInterestCalculationDate"]) = ("-0.010000", "2026-12-05");

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { $"interest-below-zero {Account} -0.01" }));
    }

    /// <summary>The package says the figure as it is, and the new core holds none like these (MG2 R28).</summary>
    [TestCase("0.123456789", "0.123456789")]
    [TestCase("1000000000000000", "1000000000000000")]
    public async Task A_figure_of_interest_that_the_new_core_has_no_place_for_stops_the_transform(string interest, string figure)
    {
        var extract = OneAccount("100.000000", "100.000000");
        (extract.Account(Account)["interestNotPosted"], extract.Account(Account)["lastInterestCalculationDate"]) = (interest, "2026-12-05");

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { $"interest-not-taken {Account} {figure}" }));
    }

    [Test]
    public async Task A_figure_of_interest_with_eight_decimal_places_is_brought_as_it_is()
    {
        var extract = OneAccount("100.000000", "100.000000");
        (extract.Account(Account)["interestNotPosted"], extract.Account(Account)["lastInterestCalculationDate"]) = ("999999999999999.123456780", "2026-12-05");

        Assert.That((string?)(await RecordsOf(Accounts, extract))[0]["openingAccruedInterest"], Is.EqualTo("999999999999999.12345678"));
    }

    /// <summary>What is brought is what the transactions give: when that is no money, the balance that is shown does not help (MG2 R26).</summary>
    [TestCase("-37.500000", "-10.000000", "-37.5 -10")]
    [TestCase("-10.000000", "-10.000000", "-10 -10")]
    [TestCase("5.000000", "-10.000000", "5 -10")]
    [TestCase("4919.204000", "4919.204000", "4919.204 4919.204")]
    [TestCase("1000000000000000.00", "1000000000000000.00", "1000000000000000 1000000000000000")]
    public async Task An_account_whose_transactions_give_no_money_stops_the_transform(string shown, string given, string figures)
    {
        var extract = OneAccount(shown, "0");
        var transaction = extract.Records["transactions.jsonl"][0];
        (transaction["entryType"], transaction["amount"]) = (given[0] == '-' ? "DEBIT" : "CREDIT", given.TrimStart('-'));

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { $"balance-not-money {Account} {figures}" }));
    }

    [TestCase(null)]
    [TestCase("OTHER")]
    public async Task A_transaction_that_is_neither_a_credit_nor_a_debit_stops_the_transform_where_CR7_holds(string? entryType)
    {
        var extract = OneAccount("100.000000", "100.000000");
        var transaction = extract.AddTransaction(Account, "deposit", "8.000000");
        transaction["entryType"] = entryType;
        Assert.That(await NamedBy("CR7", extract), Is.Empty, "the balance is what the others give");

        extract.Account(Account)["accountBalance"] = "108.000000";
        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { $"entry-type-unknown {Account}" }));

        transaction["reversed"] = true;
        Assert.That(await NamedBy("CR7", extract), Has.Count.EqualTo(1), "one that is reversed moves no money");
    }

    [TestCase("accountBalance", "-1.000000", "closed-not-money 99-0001-0000045-000 -1")]
    [TestCase("accountBalance", "0.005000", "closed-not-money 99-0001-0000045-000 0.005")]
    [TestCase("accountBalance", "1000000000000000.00", "closed-not-money 99-0001-0000045-000 1000000000000000")]
    [TestCase("interestNotPosted", "-0.010000", "closed-interest-below-zero 99-0001-0000045-000 -0.01")]
    public async Task A_closed_account_that_no_rule_covers_stops_the_transform(string member, string value, string stop)
    {
        var extract = OneAccount("0", "0");
        extract.AddAccount(Another, WrittenExtract.First, status: "closed")[member] = value;

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { stop }));
    }

    [Test]
    public async Task A_closed_account_with_a_hold_in_place_stops_the_transform()
    {
        var extract = OneAccount("0", "0");
        extract.AddAccount(Another, WrittenExtract.First, status: "closed");
        extract.AddTransaction(Another, "onHold", "20.000000")["released"] = false;

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { $"closed-with-hold {Another}" }));
    }

    /// <summary>Neither CR2 nor CR3 has a sum for the figure. A closed account that holds nothing needs none.</summary>
    [TestCase("accountBalance")]
    [TestCase("interestNotPosted")]
    public async Task A_closed_account_with_a_figure_in_a_currency_that_the_mapping_does_not_have_stops_the_transform(string member)
    {
        var extract = OneAccount("0", "0");
        extract.AddAccount(Another, WrittenExtract.First, status: "closed")["currency"] = "AUD";
        Assert.That(await NamedBy("CR1", extract), Is.EqualTo(new[] { $"{Another} AUD" }), "as the extract has it");

        extract.Account(Another)[member] = "5.000000";
        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { $"closed-currency-unknown {Another} AUD" }));
    }

    [TestCase("accountBalance")]
    [TestCase("interestNotPosted")]
    [TestCase(null)]
    public async Task A_pending_account_that_is_not_empty_stops_the_transform(string? member)
    {
        var extract = OneAccount("0", "0");
        extract.AddAccount(Another, WrittenExtract.First, status: "submitted.and.pending.approval");
        if (member is null)
        {
            extract.AddTransaction(Another, "deposit", "5.000000")["reversed"] = true;
        }
        else
        {
            extract.Account(Another)[member] = "5.000000";
        }

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { $"pending-not-empty {Another}" }));
    }

    [Test]
    public async Task A_product_that_the_mapping_does_not_have_stops_the_transform()
    {
        var extract = Corporate(OneAccount("0", "0"), "XNZD", "SNZD");
        extract.AddEntity(WrittenExtract.Entity, "Demo Corporate 1 Limited", "49098576");
        extract.AddAccount(Another, WrittenExtract.Entity, "XNZD");

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { $"product-unknown {Another} XNZD 0" }));
    }

    /// <summary>MG2 R25: the bank is the bank that the mapping was written for.</summary>
    [TestCase("decimalPlaces", "3")]
    [TestCase("accountingRule", "accountingRuleType.accrualPeriodic")]
    [TestCase("allowOverdraft", "true")]
    [TestCase("isDormancyTrackingActive", "true")]
    [TestCase("interestCompoundingPeriodType", "savings.interest.period.savingsCompoundingInterestPeriodType.daily")]
    [TestCase("interestCalculationType", "savingsInterestCalculationType.averagedailybalance")]
    [TestCase("interestCalculationDaysInYearType", "savingsInterestCalculationDaysInYearType.days360")]
    [TestCase("interestPostingPeriodType", "savings.interest.posting.period.savingsPostingInterestPeriodType.quarterly")]
    [TestCase("savingsControlAccount", "2020-NZD")]
    [TestCase("savingsControlAccount", null)]
    [TestCase("currency", "AUD")]
    public async Task A_product_that_is_not_what_the_mapping_says_stops_the_transform_when_an_account_is_taken_on_from_it(string member, string? value)
    {
        var extract = OneAccount("100.000000", "100.000000");
        extract.AddAccount(Another, WrittenExtract.First);
        var closed = OneAccount("100.000000", "100.000000");
        Change(extract, "SNZD");
        Change(closed, "SUSD");
        closed.AddAccount(Another, WrittenExtract.First, "SUSD", status: "closed");

        Assert.That(await StopsOf(Balanced(extract)), Is.EqualTo(new[] { $"product-not-as-mapped SNZD {member}" }), "once, however many accounts there are");
        Assert.That((await Brought(closed)).Accounts, Has.Count.EqualTo(1), "a product that no account is taken on from stops nothing");

        void Change(WrittenExtract extract, string shortName)
        {
            var product = extract.Product(shortName);
            switch (member)
            {
                case "savingsControlAccount" when value is null:
                    product["accountingMappings"]!.AsObject().Remove(member);
                    break;
                case "savingsControlAccount":
                    product["accountingMappings"]![member] = value;
                    break;
                case "currency":
                    product[member] = value;
                    product["accountingMappings"]!["savingsControlAccount"] = $"2010-{value}";
                    foreach (var account in extract.Records["accounts.jsonl"].Where(account => (string?)account["product"] == shortName))
                    {
                        account[member] = value;
                    }

                    break;
                default:
                    product[member] = value switch { "3" => 3, "true" => true, _ => value };
                    break;
            }
        }
    }

    /// <summary>MG2 R25: a rate of the new core is from 0 to 100, with at most four decimal places (PE1 R9).</summary>
    [TestCase("4.38005")]
    [TestCase("100.01")]
    [TestCase("-1")]
    public async Task A_product_with_a_rate_that_the_new_core_has_none_like_stops_the_transform(string rate)
    {
        var extract = OneAccount("100.000000", "100.000000");
        (extract.Product("SNZD")["nominalAnnualInterestRate"], extract.Account(Account)["nominalAnnualInterestRate"]) = (rate, rate);
        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { "product-not-as-mapped SNZD nominalAnnualInterestRate" }));

        var corporate = Corporate(OneAccount("100.000000", "100.000000"), "CNZD", "SNZD");
        corporate.Product("CNZD")["nominalAnnualInterestRate"] = rate;
        corporate.AddEntity(WrittenExtract.Entity, "Demo Corporate 1 Limited", "49098576");
        corporate.AddAccount(Another, WrittenExtract.Entity, "CNZD");
        Assert.That((await Brought(corporate)).Accounts, Has.Count.EqualTo(2), "a package names no rate of a corporate product");
    }

    [Test]
    public async Task An_account_with_two_faults_is_listed_with_both()
    {
        var extract = OneAccount("100.000000", "100.000000");
        (extract.Account(Account)["allowOverdraft"], extract.Account(Account)["activatedOnDate"]) = (true, null);

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { $"opened-on-unread {Account}", $"overdraft-allowed {Account}" }));
    }

    [TestCase("0.10", true)]
    [TestCase("7970.950000", true)]
    [TestCase("0", true)]
    [TestCase("-0.01", true)]
    [TestCase("4919.204", false)]
    [TestCase("-0.005", false)]
    [TestCase("999999999999999.99", true)]
    [TestCase("1000000000000000", false)]
    [TestCase("-1000000000000000", false)]
    public void An_amount_is_money_with_15_digits_before_the_point_and_two_decimal_places_or_fewer_the_zeros_at_its_end_aside(string amount, bool money) =>
        Assert.That(MappingCurrency.IsMoney(ReadAmount.Of(amount)!.Value), Is.EqualTo(money));

    /// <summary>One person with a tax number and one account on SNZD, which shows one balance and whose one deposit gives another.</summary>
    private static WrittenExtract OneAccount(string shown, string given)
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson(WrittenExtract.First, "David", "White", "49091850");
        extract.AddAccount(Account, WrittenExtract.First, balance: shown);
        extract.AddTransaction(Account, "deposit", given);
        return Balanced(extract);
    }

    /// <summary>The extract with one product more, made like another, which pays nothing and withholds nothing.</summary>
    private static WrittenExtract Corporate(WrittenExtract extract, string shortName, string like)
    {
        var product = extract.Product(like).DeepClone().AsObject();
        (product["shortName"], product["nominalAnnualInterestRate"], product["withHoldTax"], product["taxGroup"]) = (shortName, "0.000000", false, null);
        extract.Records["products.jsonl"].Add(product);
        return extract;
    }

    private static string Key(string named) => named.Split(' ')[0];
}
