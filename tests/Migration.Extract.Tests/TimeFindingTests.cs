using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG2 R17: the findings of time: accounts that nobody uses, and business that was back-dated or undone.</summary>
public sealed class TimeFindingTests : ProfileFixture
{
    private const string First = "99-0001-0000037-000";
    private const string Second = "99-0001-0000045-000";
    private const string Third = "99-0001-0000053-000";

    [Test]
    public async Task An_active_account_that_was_last_used_365_days_before_the_open_date_is_found()
    {
        var extract = Accounts();
        extract.Account(First)["lastActiveTransactionDate"] = "2025-12-06";
        extract.Account(Second)["lastActiveTransactionDate"] = "2025-12-07";
        (extract.Account(Third)["lastActiveTransactionDate"], extract.Account(Third)["status"]) = ("2024-01-31", "savingsAccountStatusType.closed");

        Assert.That(await FoundIn(extract, "unused-a-year"), Is.EqualTo(new[] { $"{First} 2025-12-06" }));
    }

    [Test]
    public async Task A_last_use_that_is_not_the_latest_deposit_or_withdrawal_that_stands_is_found_with_both_dates()
    {
        var extract = Accounts();
        extract.AddTransaction(First, "deposit", "10.00", "2026-11-03");
        extract.AddTransaction(First, "withdrawal", "1.00", "2026-11-09")["reversed"] = true;
        extract.Account(First)["lastActiveTransactionDate"] = "2026-11-09";
        extract.AddTransaction(Second, "deposit", "10.00", "2026-11-05");
        extract.AddTransaction(Second, "withdrawal", "1.00", "2026-11-04");
        extract.AddTransaction(Second, "interestPosting", "1.00", "2026-12-01");
        extract.AddTransaction(Second, "onHold", "1.00", "2026-12-02")["released"] = false;
        extract.Account(Second)["lastActiveTransactionDate"] = "2026-11-05";

        Assert.That(
            await FoundIn(extract, "last-use-not-transactions"),
            Is.EqualTo(new[] { $"{First} 2026-11-09 2026-11-03" }), "the third has no deposit and no withdrawal, and the date on which it was activated");
    }

    [Test]
    public async Task A_last_use_or_an_activation_that_is_not_there_is_none()
    {
        var extract = Accounts();
        extract.Account(First)["lastActiveTransactionDate"] = null;
        extract.Account(Second)["activatedOnDate"] = null;
        (extract.Account(Third)["lastActiveTransactionDate"], extract.Account(Third)["activatedOnDate"]) = (null, null);

        Assert.That(await FoundIn(extract, "last-use-not-transactions"), Is.EqualTo(new[] { $"{First} none 2026-11-01", $"{Second} 2026-11-01 none" }));
    }

    [Test]
    public async Task A_deposit_or_a_withdrawal_that_was_booked_after_its_date_is_back_dated_and_an_interest_posting_is_not()
    {
        var extract = Accounts();
        extract.AddTransaction(First, "deposit", "10.00", "2026-11-03", "2026-11-05");
        extract.AddTransaction(First, "deposit", "10.00", "2026-11-04", "2026-11-05")["reversed"] = true;
        extract.AddTransaction(First, "deposit", "10.00", "2026-11-05");
        extract.AddTransaction(Second, "interestPosting", "1.00", "2026-12-01", "2026-12-03");
        extract.AddTransaction(Third, "withdrawal", "1.00", "2026-11-03", "2026-11-04");

        Assert.That(await FoundIn(extract, "back-dated"), Is.EqualTo(new[] { $"{First} 2", $"{Third} 1" }));
    }

    [Test]
    public async Task A_deposit_or_a_withdrawal_that_was_reversed_is_undone_and_an_interest_posting_is_not()
    {
        var extract = Accounts();
        extract.AddTransaction(First, "withdrawal", "1.00")["reversed"] = true;
        extract.AddTransaction(Second, "interestPosting", "1.00", "2026-12-01")["reversed"] = true;

        Assert.That(await FoundIn(extract, "undone"), Is.EqualTo(new[] { $"{First} 1" }));
    }

    /// <summary>R18: a bank with every kind of finding is profiled like a clean one.</summary>
    [Test]
    public async Task An_extract_with_every_finding_is_profiled_and_no_record_is_left_out()
    {
        var extract = WrittenExtract.Small();
        extract.AddPerson("X1", "DAVID", "WHITE", "49-091-850");
        extract.AddPerson("C100001", "Tom", "Black", "136410133");
        extract.AddPerson("C000007", "Ann", "Green", "applied for");
        extract.AddPerson("C000008", "Sue", "Grey");
        extract.AddAccount("99-0001-0000038-000", "X1", subStatus: "block")["nominalAnnualInterestRate"] = "1";
        extract.AddAccount("99-0001-0500007-000", "C100001", balance: "0.87", status: "closed")["interestNotPosted"] = "0.37";
        extract.AddAccount("99-0001-0000010-000", "C000007", status: "rejected");
        var last = extract.AddAccount("99-0001-0000029-000", "C000008", balance: "-1.234");
        last["savingsAmountOnHold"] = "5";
        extract.AddTransaction("99-0001-0000029-000", "deposit", "1.00", "2026-11-03", "2026-11-05")["reversed"] = true;
        last["lastActiveTransactionDate"] = "2024-01-31";

        var lines = await LinesOf(extract);

        var findings = lines.Where(line => line.StartsWith("findings ", StringComparison.Ordinal)).ToList();
        Assert.That(findings, Has.Count.EqualTo(25).And.None.EndsWith(" 0"));
        foreach (var file in extract.Records)
        {
            Assert.That(lines, Does.Contain($"records {file.Key} {file.Value.Count}"));
        }

        Assert.That(Output, Does.Contain($"\nfound {lines.Count(line => line.StartsWith("found ", StringComparison.Ordinal))}\n"));
    }

    /// <summary>Three active accounts of one customer, last used on the day on which they were activated.</summary>
    private static WrittenExtract Accounts()
    {
        var extract = WrittenExtract.Small().WithNobody();
        extract.AddPerson("C000004", "David", "White");
        foreach (var number in new[] { First, Second, Third })
        {
            extract.AddAccount(number, "C000004");
        }

        return extract;
    }
}
