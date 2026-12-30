using System.Globalization;
using System.Text.Json.Nodes;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R19: every transaction of every account, and which holds are in place.</summary>
public sealed class TransactionTests : ExtractFixture
{
    [Test]
    public async Task Every_transaction_is_one_record_whatever_its_kind_an_undone_one_too()
    {
        Fill();

        await IsMade();

        Assert.That(Lines("transactions.jsonl").Where(line => line.Contains(SmallBank.Used, StringComparison.Ordinal)), Is.EqualTo(new[]
        {
            Record("2026-11-01", "deposit", "CREDIT", "1000.000000", "1000.000000", externalId: "GEN-20261101-00001"),
            Record("2026-11-03", "onHold", "DEBIT", "100.000000", "900.000000", released: "true"),
            Record("2026-11-04", "release", "CREDIT", "100.000000", "1000.000000"),
            Record("2026-11-10", "withdrawal", "DEBIT", "200.500000", "799.500000", externalId: "GEN-20261110-00001"),
            Record("2026-11-12", "withdrawal", "DEBIT", "50.000000", "0.000000", reversed: "true", externalId: "GEN-20261112-00001"),
            Record("2026-12-01", "interestPosting", "CREDIT", "2.660000", "802.160000"),
            Record("2026-12-01", "withholdTax", "DEBIT", "0.470000", "801.690000"),
            Record("2026-12-03", "onHold", "DEBIT", "25.000000", "776.690000", released: "false"),
        }));
        Assert.That(Lines("transactions.jsonl"), Has.Length.EqualTo(11));
    }

    [Test]
    public async Task An_account_with_450_transactions_is_searched_by_the_number_of_the_page()
    {
        var bank = Fill();
        Bank.BusinessDate = SmallBank.Closed;
        for (var n = 0; n < 450; n++)
        {
            bank[SmallBank.Blocked].Deposit(1m, externalId: $"GEN-{n:00000}");
        }

        Bank.BusinessDate = SmallBank.Open;
        Bank.RunJob();

        await IsMade();

        var searches = Bank.Requests.Where(request => request.Path == $"/savingsaccounts/{bank[SmallBank.Blocked].Id}/transactions/search").ToList();
        Assert.That(searches.Select(request => request.Parameter("offset")), Is.EqualTo(new[] { "0", "1", "2" }));
        Assert.That(Lines("transactions.jsonl"), Has.Length.EqualTo(461).And.Unique);
    }

    [Test]
    public async Task For_each_account_the_holds_that_are_not_released_add_up_to_its_amount_on_hold()
    {
        Fill();

        await IsMade();

        var inPlace = Lines("transactions.jsonl").Select(line => JsonNode.Parse(line)!)
            .Where(transaction => (bool?)transaction["released"] == false)
            .GroupBy(transaction => (string)transaction["account"]!)
            .ToDictionary(holds => holds.Key, holds => holds.Sum(hold => Number(hold["amount"])));
        foreach (var account in Lines("accounts.jsonl").Select(line => JsonNode.Parse(line)!))
        {
            Assert.That(inPlace.GetValueOrDefault((string)account["externalId"]!), Is.EqualTo(Number(account["savingsAmountOnHold"])), account.ToJsonString());
        }
    }

    private static decimal Number(JsonNode? amount) => amount is null ? 0m : decimal.Parse((string)amount!, CultureInfo.InvariantCulture);

    private static string Record(
        string date, string type, string entryType, string amount, string balance, string reversed = "false", string? externalId = null, string released = "null") =>
        $$"""{"account":"{{SmallBank.Used}}","date":"{{date}}","submittedOnDate":"{{date}}","transactionType":"savingsAccountTransactionType.{{type}}","entryType":"{{entryType}}","amount":"{{amount}}","runningBalance":"{{balance}}","reversed":{{reversed}},"externalId":{{(externalId is null ? "null" : $"\"{externalId}\"")}},"released":{{released}}}""";
}
