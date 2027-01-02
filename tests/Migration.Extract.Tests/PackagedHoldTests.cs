using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG9 R8 and R13: the holds and the account freeze that an account is taken on with, and the cleansing rule CR6.</summary>
public sealed class PackagedHoldTests : PackageFixture
{
    private const string Accounts = "accounts.jsonl";
    private const string Used = WrittenExtract.Used;

    /// <summary>The members in the order of their table, one record on a line, and the lines in ordinal order (R10 and R13).</summary>
    [Test]
    public async Task The_accounts_of_the_small_extract_are_written_whole()
    {
        var lines = await LinesOf(Accounts, WrittenExtract.Small());

        Assert.That(lines, Is.EqualTo(new[]
        {
            """{"accountNumber":"99-0001-0000037-000","customerNumber":"C000004","productCode":"SNZD","currency":"NZD","firstOpenedOn":"2026-11-01","unusedSince":"2026-11-10","balance":"801.69","openingAccruedInterest":"0","freeze":null,"holds":[{"amount":"25","statedReason":"Taken on: hold of 2026-12-03, reference GEN-00005"}]}""",
            """{"accountNumber":"99-0001-0000037-001","customerNumber":"C000004","productCode":"SUSD","currency":"USD","firstOpenedOn":"2026-11-01","unusedSince":"2026-11-03","balance":"500","openingAccruedInterest":"0","freeze":null,"holds":[]}""",
            """{"accountNumber":"99-0001-0000045-000","customerNumber":"C000005","productCode":"SNZD","currency":"NZD","firstOpenedOn":"2026-11-01","unusedSince":"2026-11-04","balance":"250","openingAccruedInterest":"0","freeze":null,"holds":[]}""",
            """{"accountNumber":"99-0001-0000053-000","customerNumber":"C000006","productCode":"SNZD","currency":"NZD","firstOpenedOn":"2026-11-01","unusedSince":"2026-11-05","balance":"1000","openingAccruedInterest":"0","freeze":null,"holds":[]}""",
        }));
    }

    [TestCase("blockDebit", "debits", "Taken on with a block on debits")]
    [TestCase("block", "allActivity", "Taken on with a block on all activity")]
    [TestCase("blockCredit", "allActivity", "Taken on with a block on credits, kept as a block on all activity", Used)]
    public async Task A_block_becomes_an_account_freeze_and_the_account_keeps_what_it_has(string subStatus, string blocks, string reason, params string[] named)
    {
        var extract = WrittenExtract.Small();
        var account = extract.Account(Used);
        account["subStatus"] = $"SavingsAccountSubStatusEnum.{subStatus}";
        (account["interestNotPosted"], account["lastInterestCalculationDate"]) = ("0.400000", "2026-12-05");

        Assert.That(await NamedBy("CR6", extract), Is.EqualTo(named));
        var record = (await RecordsOf(Accounts, extract))[0];
        Assert.That(record["freeze"], Is.Not.Null);
        Assert.That(record["freeze"]!.ToJsonString(), Is.EqualTo($$"""{"blocks":"{{blocks}}","statedReason":"{{reason}}"}"""));
        Assert.That(((string?)record["balance"], (string?)record["openingAccruedInterest"], record["holds"]!.AsArray().Count), Is.EqualTo(("801.69", "0.4", 1)));
    }

    [Test]
    public async Task A_hold_in_place_is_brought_with_its_date_and_its_reference()
    {
        var extract = WithHolds(("20.000000", "GEN-20261201-00006"));

        Assert.That(await Holds(extract), Is.EqualTo(new[] { "20 Taken on: hold of 2026-12-01, reference GEN-20261201-00006" }));
    }

    /// <summary>The longest stated reason that the new core takes has 140 characters: there is room for 100 of a reference.</summary>
    [TestCase(null, false)]
    [TestCase("", false)]
    [TestCase("100", true)]
    [TestCase("101", false)]
    public async Task A_hold_with_no_reference_or_one_that_is_too_long_is_brought_without_it(string? reference, bool isThere)
    {
        reference = reference is "100" or "101" ? new string('R', reference == "100" ? 100 : 101) : reference;

        Assert.That(await Holds(WithHolds(("20.000000", reference))), Is.EqualTo(new[] { $"20 Taken on: hold of 2026-12-01{(isThere ? $", reference {reference}" : "")}" }));
    }

    /// <summary>The new core takes no stated reason with a control character (CL5). One that is too long to be brought stops nothing.</summary>
    [Test]
    public async Task A_hold_whose_reference_holds_a_control_character_stops_the_transform()
    {
        Assert.That(await StopsOf(WithHolds(("20.000000", "GEN\t6"))), Is.EqualTo(new[] { $"hold-reference-not-taken {Used}" }));

        Assert.That(await Holds(WithHolds(("20.000000", $"{new string('R', 100)}\t"))), Is.EqualTo(new[] { "20 Taken on: hold of 2026-12-01" }));
    }

    [Test]
    public async Task A_hold_that_was_released_and_one_that_is_reversed_are_not_brought()
    {
        var extract = WithHolds(("20.000000", "A"), ("5.000000", "B"), ("6.000000", "C"));
        extract.Records["transactions.jsonl"][^2]["released"] = true;
        extract.Records["transactions.jsonl"][^1]["reversed"] = true;
        extract.Account(Used)["savingsAmountOnHold"] = "20.000000";

        Assert.That(await Holds(extract), Is.EqualTo(new[] { "20 Taken on: hold of 2026-12-01, reference A" }));
    }

    /// <summary>R8: the lines of an extract are in the ordinal order of their text, and there the amount comes before the reference.</summary>
    [Test]
    public async Task The_holds_of_an_account_are_in_the_order_of_their_lines_in_the_extract()
    {
        string[] inOrder = ["10.5 Taken on: hold of 2026-12-01, reference C", "20 Taken on: hold of 2026-12-01, reference A", "20 Taken on: hold of 2026-12-01, reference B"];

        Assert.That(await Holds(WithHolds(("20.000000", "B"), ("20.000000", "A"), ("10.500000", "C"))), Is.EqualTo(inOrder));
        Assert.That(await Holds(WithHolds(("10.500000", "C"), ("20.000000", "A"), ("20.000000", "B"))), Is.EqualTo(inOrder));
    }

    [Test]
    public async Task A_sub_status_that_the_mapping_does_not_have_stops_the_transform()
    {
        var extract = WrittenExtract.Small();
        extract.Account(Used)["subStatus"] = "SavingsAccountSubStatusEnum.dormant";

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { $"block-unknown {Used} dormant" }));
    }

    [TestCase("26.000000", "26 25")]
    [TestCase(null, "0 25")]
    public async Task Holds_that_are_not_the_amount_on_hold_stop_the_transform(string? onHold, string figures)
    {
        var extract = WrittenExtract.Small();
        extract.Account(Used)["savingsAmountOnHold"] = onHold;

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { $"holds-not-on-hold {Used} {figures}" }));
    }

    /// <summary>The holds fit the balance that the account shows, and not the one that it is brought with.</summary>
    [Test]
    public async Task Holds_above_the_balance_that_is_brought_stop_the_transform()
    {
        var extract = WithHolds(("900.000000", "A"));
        extract.Account(Used)["accountBalance"] = "1000.000000";

        Assert.That(await StopsOf(extract), Is.EqualTo(new[] { $"holds-above-balance {Used} 900 801.69" }));
    }

    [Test]
    public async Task Holds_as_high_as_the_balance_are_brought()
    {
        Assert.That(await Holds(WithHolds(("801.690000", "A"))), Is.EqualTo(new[] { "801.69 Taken on: hold of 2026-12-01, reference A" }));
    }

    [TestCase("0.000000", "0")]
    [TestCase("20.005000", "20.005")]
    [TestCase("-20.000000", "-20")]
    public async Task A_hold_of_an_amount_that_is_no_money_stops_the_transform(string amount, string figure)
    {
        Assert.That(await StopsOf(WithHolds((amount, "A"))), Is.EqualTo(new[] { $"hold-not-money {Used} {figure}" }));
    }

    [Test]
    public async Task A_hold_of_an_amount_that_is_larger_than_any_money_stops_the_transform() =>
        Assert.That(await StopsOf(WithHolds(("1000000000000000", "A"))), Is.EqualTo(new[] { $"hold-not-money {Used} 1000000000000000", $"holds-above-balance {Used} 1000000000000000 801.69" }));

    /// <summary>The first account of the small extract, with these holds in place of its own, each dated 2026-12-01.</summary>
    private static WrittenExtract WithHolds(params (string Amount, string? Reference)[] holds)
    {
        var extract = WrittenExtract.Small();
        extract.Records["transactions.jsonl"].RemoveAll(transaction => (string?)transaction["transactionType"] == "savingsAccountTransactionType.onHold");
        foreach (var (amount, reference) in holds)
        {
            var hold = extract.AddTransaction(Used, "onHold", amount, "2026-12-01");
            (hold["released"], hold["externalId"]) = (false, reference);
        }

        extract.Account(Used)["savingsAmountOnHold"] = holds.Sum(hold => decimal.Parse(hold.Amount, System.Globalization.CultureInfo.InvariantCulture)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return extract;
    }

    /// <summary>The holds of the first account in the package of an extract: the amount and the stated reason of each.</summary>
    private async Task<string[]> Holds(WrittenExtract extract)
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }

        var record = (await RecordsOf(Accounts, extract))[0];
        Assert.That(record["holds"], Is.Not.Null, "an account has the member, also with no hold");
        return [.. record["holds"]!.AsArray().Select(hold => $"{hold!["amount"]} {hold["statedReason"]}")];
    }
}
