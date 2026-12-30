using System.Text.Json.Nodes;
using MyBank.FineractStandIn;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R18, R22 and R23: the accounts, whatever their state, with Fineract's own figures.</summary>
public sealed class AccountTests : ExtractFixture
{
    [Test]
    public async Task An_account_is_one_record_with_its_customer_its_product_and_what_Fineract_says_of_it()
    {
        Fill();

        await IsMade();

        Assert.That(Lines("accounts.jsonl"), Has.Length.EqualTo(5));
        Assert.That(Lines("accounts.jsonl")[0], Is.EqualTo(
            """{"externalId":"99-0001-0000010-000","client":"C000002","product":"SNZD","currency":"NZD","status":"savingsAccountStatusType.active","subStatus":"SavingsAccountSubStatusEnum.none","submittedOnDate":"2026-11-01","approvedOnDate":"2026-11-01","activatedOnDate":"2026-11-01","closedOnDate":null,"nominalAnnualInterestRate":"3.650000","withHoldTax":true,"allowOverdraft":false,"taxGroup":"Withholding tax (NZD)","lastActiveTransactionDate":"2026-11-10","savingsAmountOnHold":"25.000000","accountBalance":"801.690000","availableBalance":"776.690000","totalDeposits":"1000.000000","totalWithdrawals":"200.500000","totalInterestEarned":"3.060000","totalInterestPosted":"2.660000","totalWithholdTax":"0.470000","interestNotPosted":"0.400000","lastInterestCalculationDate":"2026-12-05","interestPostedTillDate":"2026-12-01"}"""));
    }

    [Test]
    public async Task An_account_that_is_blocked_one_that_is_closed_and_one_that_was_never_approved_are_there()
    {
        Fill();

        await IsMade();

        Assert.That(Account(SmallBank.Blocked, "status", "subStatus", "client", "product"), Is.EqualTo(new[]
        {
            "savingsAccountStatusType.active", "SavingsAccountSubStatusEnum.blockDebit", "C000001", "SUSD",
        }));
        Assert.That(Account(SmallBank.PaidOut, "status", "closedOnDate", "accountBalance"), Is.EqualTo(new[] { "savingsAccountStatusType.closed", "2026-11-20", "0.000000" }));
        Assert.That(
            Account(SmallBank.Applied, "status", "submittedOnDate", "approvedOnDate", "activatedOnDate", "closedOnDate", "lastActiveTransactionDate", "lastInterestCalculationDate"),
            Is.EqualTo(new[] { "savingsAccountStatusType.submitted.and.pending.approval", "2026-11-01", null, null, null, null, null }));
    }

    [Test]
    public async Task An_account_has_its_own_rate_which_is_not_always_its_products()
    {
        const string Changed = "99-0001-0000061-000";
        var bank = Fill();
        var product = Bank.AddProduct("RAUD", "Its rate was changed", "AUD", 4.38m, Bank.AddChart("AUD").Accounting, id: 71);
        Bank.AddAccount(Changed, product, 71, bank.Person).OpenedOn(SmallBank.Closed).Rate = 3.65m;

        await IsMade();

        Assert.That(Account(Changed, "nominalAnnualInterestRate"), Is.EqualTo(new[] { "3.650000" }));
        Assert.That(Lines("products.jsonl").Single(line => line.Contains("\"RAUD\"", StringComparison.Ordinal)), Does.Contain("\"nominalAnnualInterestRate\":\"4.380000\""));
    }

    [Test]
    public async Task A_balance_that_its_transactions_do_not_explain_comes_as_it_is()
    {
        var bank = Fill();
        bank[SmallBank.Used].ShiftBalance(-37.50m - bank[SmallBank.Used].Balance);
        bank[SmallBank.Blocked].ShiftBalance(4419.204m);

        await IsMade();

        Assert.That(Account(SmallBank.Used, "accountBalance"), Is.EqualTo(new[] { "-37.500000" }));
        Assert.That(Account(SmallBank.Blocked, "accountBalance"), Is.EqualTo(new[] { "4919.204000" }));
    }

    [Test]
    public async Task With_455_accounts_the_list_is_asked_for_in_three_pages_and_each_is_a_record()
    {
        var bank = Fill();
        for (var n = 0; n < 450; n++)
        {
            Bank.AddAccount($"99-0002-{n:0000000}-000", bank.Savings, 100 + n, bank.Person).OpenedOn(SmallBank.Closed);
        }

        await IsMade();

        Assert.That(
            Bank.Requests.Where(request => request.Path == "/savingsaccounts").Select(request => request.Parameter("offset")), Is.EqualTo(new[] { "0", "200", "400" }));
        Assert.That(Lines("accounts.jsonl"), Has.Length.EqualTo(455).And.Unique);
    }

    [Test]
    public async Task An_account_with_no_account_number_and_two_with_one_number_refuse_the_extract()
    {
        var bank = Fill();
        bank[SmallBank.Applied].HasNoExternalId = true;
        Bank.AddAccount(SmallBank.Unused, bank.Savings, 71, bank.Person).OpenedOn(SmallBank.Closed);

        await IsRefused("accounts with no externalId, by Fineract's id: 4", $"accounts with the one externalId {SmallBank.Unused}, by Fineract's id: 5, 71");
    }

    [TestCase("1.0E+3")]
    [TestCase("\"801.69\"")]
    public async Task An_amount_with_an_exponent_and_one_that_is_a_text_fail_as_unexpected(string sent)
    {
        Fill();
        await Extract();
        var list = Bank.Requests.Single(request => request.Path == "/savingsaccounts");
        Error.GetStringBuilder().Clear();
        Output.GetStringBuilder().Clear();
        Directory.Delete(Folder, recursive: true);
        Bank.AnswerNextWith(200, (await Raw(list)).Replace("801.690000", sent, StringComparison.Ordinal), request => request.Path == "/savingsaccounts");

        Assert.That(await Extract(), Is.EqualTo(1));

        Assert.That(Error.ToString(), Does.Contain("unexpected").And.Contain("summary.accountBalance"));
        AssertNoFile();
    }

    private string?[] Account(string number, params string[] members)
    {
        var record = JsonNode.Parse(Lines("accounts.jsonl").Single(line => line.StartsWith($"{{\"externalId\":\"{number}\"", StringComparison.Ordinal)))!;
        return [.. members.Select(member => (string?)record[member])];
    }
}
