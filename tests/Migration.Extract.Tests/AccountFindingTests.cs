using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG2 R15: the findings of accounts: their rate, their state, their block, and what a closed one still shows.</summary>
public sealed class AccountFindingTests : ProfileFixture
{
    private const string First = "99-0001-0000037-000";
    private const string Second = "99-0001-0000045-000";
    private const string Third = "99-0001-0000053-000";
    private const string Fourth = "99-0001-0000010-000";

    [Test]
    public async Task An_account_whose_rate_is_not_its_products_is_found_with_both()
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson("C000004", "David", "White");
        extract.Product("SNZD")["nominalAnnualInterestRate"] = "4.380000";
        extract.AddAccount(First, "C000004")["nominalAnnualInterestRate"] = "3.650000";
        extract.AddAccount(Second, "C000004")["nominalAnnualInterestRate"] = "4.38";
        extract.AddAccount(Third, "C000004", status: "closed")["nominalAnnualInterestRate"] = "0";

        Assert.That(await FoundIn(extract, "rate-not-products"), Is.EqualTo(new[] { $"{First} 3.65 4.38", $"{Third} 0 4.38" }), "rates are compared as decimals, in any state");
    }

    [Test]
    public async Task An_account_that_is_neither_active_nor_closed_is_found_with_its_state()
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson("C000004", "David", "White");
        extract.AddAccount(First, "C000004", status: "submitted.and.pending.approval");
        extract.AddAccount(Second, "C000004", status: "rejected");
        extract.AddAccount(Third, "C000004", status: "closed");
        extract.AddAccount(Fourth, "C000004")["status"] = "somethingElse.active";

        Assert.That(
            await FoundIn(extract, "state-unknown"), Is.EqualTo(new[] { $"{Fourth} somethingElse.active", $"{First} submitted.and.pending.approval", $"{Second} rejected" }));
    }

    [Test]
    public async Task An_account_with_a_sub_status_is_found_as_blocked_whatever_it_is()
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson("C000004", "David", "White");
        extract.AddAccount(First, "C000004", subStatus: "blockCredit");
        extract.AddAccount(Second, "C000004", subStatus: "dormant");
        extract.AddAccount(Third, "C000004");

        Assert.That(await FoundIn(extract, "blocked"), Is.EqualTo(new[] { $"{First} blockCredit", $"{Second} dormant" }));
    }

    [Test]
    public async Task A_closed_account_is_found_when_it_shows_a_balance_and_when_it_shows_interest()
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson("C000004", "David", "White");
        extract.AddAccount(First, "C000004", balance: "0.870000", status: "closed");
        extract.AddAccount(Second, "C000004", balance: "0.000000", status: "closed")["interestNotPosted"] = "1.530000";
        extract.AddAccount(Third, "C000004", balance: "-2.10", status: "closed")["interestNotPosted"] = "0.37";
        var none = extract.AddAccount(Fourth, "C000004", status: "closed");
        (none["accountBalance"], none["interestNotPosted"]) = (null, null);
        extract.AddAccount("99-0001-0000029-000", "C000004", balance: "5.00")["interestNotPosted"] = "0.10";

        var lines = await LinesOf(extract);

        Assert.That(Found(lines, "closed-with-balance"), Is.EqualTo(new[] { $"{First} 0.87", $"{Third} -2.1" }), "no figure counts as zero, and an active account is not closed");
        Assert.That(Found(lines, "closed-with-interest"), Is.EqualTo(new[] { $"{Second} 1.53", $"{Third} 0.37" }));
    }
}
