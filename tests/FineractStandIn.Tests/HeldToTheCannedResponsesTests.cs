using System.Text.Json;
using MyBank.FineractStandIn.Tests.Support;

namespace MyBank.FineractStandIn.Tests;

/// <summary>
/// CH9 R34: for each canned response, the stand-in is put into the state it was taken from and sent the same request.
/// Every member the adapter reads is there, of the same JSON type and with the same value, a number in the same text.
/// </summary>
public sealed class HeldToTheCannedResponsesTests
{
    private const long Deposits = 3;

    private static readonly string[] EntryMembers =
    [
        "id", "glAccountId", "entityId", "transactionId", "entryType.value", "amount", "currency.code", "transactionDate",
        "submittedOnDate", "transactionDetails.transactionId", "transactionDetails.transactionType.code",
    ];

    [Test]
    public async Task The_business_date()
    {
        await using var bank = await Empty();
        bank.BusinessDate = new DateOnly(2026, 12, 6);

        await AssertSame(bank, "/businessdate", "baseline/businessdate", 200, ["[].type", "[].date"]);
    }

    [Test]
    public async Task The_account()
    {
        await using var bank = await Empty();
        bank.BusinessDate = new DateOnly(2026, 12, 6);
        var account = bank.AddAccount("99-0001-0000002-000", bank.AddProduct("CNZD", "NZD", 2, Deposits, id: 3), id: 1);
        account.Deposit(390609.25m);
        account.Hold(9962.45m);

        await AssertSame(
            bank, "/savingsaccounts/external-id/99-0001-0000002-000", "baseline/savingsaccounts_external-id_99-0001-0000002-000", 200,
            ["id", "externalId", "savingsProductId", "currency.code", "status.code", "summary.accountBalance", "summary.availableBalance"]);
    }

    [Test]
    public async Task The_product()
    {
        await using var bank = await Empty();
        bank.AddProduct("CNZD", "NZD", 2, Deposits, id: 3);

        await AssertSame(bank, "/savingsproducts/3", "baseline/savingsproducts_3", 200, ["id", "shortName", "accountingMappings.savingsControlAccount.id"]);
    }

    [Test]
    public async Task The_unknown_account()
    {
        await using var bank = await Empty();

        await AssertSame(
            bank, "/savingsaccounts/external-id/99-0001-0099999-000", "baseline/savingsaccounts_external-id_99-0001-0099999-000.404", 404,
            ["userMessageGlobalisationCode", "errors[].userMessageGlobalisationCode"]);
    }

    [TestCase(0)]
    [TestCase(3)]
    [TestCase(5)]
    public async Task The_journal_of_an_account_with_interest_and_tax(int offset)
    {
        await using var bank = await Empty();
        var account = bank.AddAccount("99-0001-0000045-000", bank.AddProduct("SNZD", "NZD", 2, Deposits, id: 1), id: 8);
        Book(bank, new(2026, 11, 1), 25, 44, () => account.Deposit(4731.81m));
        Book(bank, new(2026, 11, 9), 335, 638, () => account.Deposit(4272.26m));
        Book(bank, new(2026, 11, 24), 938, 1675, () => account.Withdraw(1051.98m));
        Book(bank, new(2026, 12, 1), 1279, 2232, () => account.PostInterest(22.86m));
        Book(bank, new(2026, 12, 1), 1278, 2234, () => account.WithholdTax(4.00m));

        var path = Caller.JournalPath(8, Deposits, offset, 200);
        await AssertSame(bank, path, $"baseline/journalentries_savingsId=8_glAccountId=3_offset={offset}_limit=200_transactionDetails=true", 200, Entries);
    }

    [Test]
    public async Task The_look_at_the_end_of_a_journal_without_details()
    {
        await using var bank = await Empty();
        var account = bank.AddAccount("99-0001-0000045-000", bank.AddProduct("SNZD", "NZD", 2, Deposits, id: 1), id: 8);
        bank.BusinessDate = new DateOnly(2026, 11, 1);
        for (var n = 0; n < 4; n++)
        {
            account.Deposit(1m);
        }

        Book(bank, new(2026, 12, 1), 1278, 2234, () => account.WithholdTax(4.00m));

        await AssertSame(
            bank, Caller.JournalPath(8, Deposits, 4, 2, details: false), "baseline/journalentries_savingsId=8_glAccountId=3_offset=4_limit=2", 200,
            ["totalFilteredRecords", "pageItems[].id"]);
    }

    [Test]
    public async Task The_journal_of_an_undone_deposit()
    {
        await using var bank = await Empty();
        var account = bank.AddAccount("CHK-A-1", bank.AddProduct("CNZD", "NZD", 2, Deposits, id: 3), id: 219);
        var today = new DateOnly(2026, 12, 6);
        Book(bank, today, 1883, 3330, () => account.Deposit(100m, new(2026, 11, 1)));
        Book(bank, today, 1884, 3332, () => account.Deposit(200m, new(2026, 11, 2)));
        Book(bank, today, 1885, 3334, () => account.Deposit(300m, new(2026, 11, 3)));
        Book(bank, today, 1886, 3335, () => account.Withdraw(50m, new(2026, 11, 4)));
        account.Release(account.Hold(10m));
        bank.NextEntryId = 3337;
        account.Undo(1884);

        await AssertSame(
            bank, Caller.JournalPath(219, Deposits, 0, 200), "checks/journalentries_savingsId=219_glAccountId=3_offset=0_limit=200_transactionDetails=true", 200, Entries);
    }

    [TestCase("baseline/businessdate_unknown-tenant.400", 400)]
    [TestCase("baseline/businessdate_wrong-password.401", 401)]
    public async Task A_request_it_does_not_let_in(string canned, int status)
    {
        await using var bank = await Empty();
        using var call = status == 400 ? new Caller(bank, tenant: "nosuch") : new Caller(bank, password: "not-the-password");

        await AssertSame(call, "/businessdate", canned, status, ["status", "error", "path"]);
    }

    private static string[] Entries => ["totalFilteredRecords", .. EntryMembers.Select(member => "pageItems[]." + member)];

    private static async Task<StandIn> Empty() => await StandIn.Start();

    /// <summary>Books on a business date, with the ids Fineract gave the transaction and its entry.</summary>
    private static void Book(StandIn bank, DateOnly date, long transaction, long entry, Action booking)
    {
        bank.BusinessDate = date;
        bank.NextTransactionId = transaction;
        bank.NextEntryId = entry;
        booking();
    }

    private static async Task AssertSame(StandIn bank, string path, string canned, int status, string[] members)
    {
        using var call = new Caller(bank);
        await AssertSame(call, path, canned, status, members);
    }

    private static async Task AssertSame(Caller call, string path, string canned, int status, string[] members)
    {
        var (answered, body) = await call.Send(path);
        using var expected = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(TestContext.CurrentContext.TestDirectory, "Canned", canned + ".json")));

        Assert.That(answered, Is.EqualTo(status), body.GetRawText());
        foreach (var member in members)
        {
            Assert.That(Read(body, member), Is.EqualTo(Read(expected.RootElement, member)), member);
        }
    }

    /// <summary>The JSON type and the exact text at a path: <c>a.b</c> goes into a member, and <c>a[]</c> into each element.</summary>
    private static List<string> Read(JsonElement element, string path)
    {
        if (path.Length == 0)
        {
            return [$"{element.ValueKind} {element.GetRawText()}"];
        }

        if (path.StartsWith("[]", StringComparison.Ordinal))
        {
            var rest = path[2..].TrimStart('.');
            return [.. element.EnumerateArray().SelectMany((item, at) => Read(item, rest).Select(text => $"[{at}] {text}"))];
        }

        var end = path.IndexOfAny(['.', '[']);
        var name = end < 0 ? path : path[..end];
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var member)
            ? Read(member, end < 0 ? string.Empty : path[end..].TrimStart('.'))
            : ["missing"];
    }
}
