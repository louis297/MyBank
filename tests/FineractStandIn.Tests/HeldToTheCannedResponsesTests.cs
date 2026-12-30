using System.Text.Json;
using MyBank.FineractStandIn.Tests.Support;

namespace MyBank.FineractStandIn.Tests;

/// <summary>
/// CH9 R34: for each canned response, the stand-in is put into the state it was taken from and sent the same request.
/// Every member the adapter reads is there, of the same JSON type and with the same value, a number in the same text.
/// </summary>
public sealed partial class HeldToTheCannedResponsesTests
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

    // ---- Bookings (CH4 R50) ----

    private const string Corporate = "99-0001-0000002-000";
    private const string Transactions = "/savingsaccounts/external-id/" + Corporate + "/transactions";
    private const string CannedWrite = "bookings/POST_savingsaccounts_external-id_" + Corporate + "_transactions_command=";
    private const string CannedLook = "bookings/savingsaccounts_external-id_" + Corporate + "_transactions_external-id_";
    private const string Withdrawn = "MB-e3574a3a1409d9c928dce2a6fd8da81c";
    private const string Undone = "MB-253a1385230d0966d9272e0dfcaf9555";
    private const string Unused = "MB-aaaa643cd801c69f3bef2f7fa0579539";

    private static readonly string[] Codes = ["userMessageGlobalisationCode", "errors[].userMessageGlobalisationCode"];

    private static readonly string[] Written = ["officeId", "clientId", "savingsId", "resourceId", "changes.paymentTypeId"];

    private static readonly string[] Transaction =
        ["id", "transactionType.code", "entryType", "accountId", "externalId", "date", "currency.code", "amount", "reversed", "submittedOnDate"];

    /// <summary>The corporate account as it was when the canned bookings were taken, with the next transaction id 1989.</summary>
    private static async Task<(StandIn Bank, StandInAccount Account)> BeforeTheBookings()
    {
        var bank = await Empty();
        bank.BusinessDate = new DateOnly(2026, 12, 6);
        var account = bank.AddAccount(Corporate, bank.AddProduct("CNZD", "NZD", 2, Deposits, id: 3), id: 1);
        account.Deposit(390609.25m);
        bank.NextTransactionId = 1989;
        return (bank, account);
    }

    private static Func<Caller, Task<(int, JsonElement)>> Write(string command, string amount, string externalId, string number = Corporate) =>
        call => call.Write(command, amount, externalId, number);

    [Test]
    public async Task The_payment_types()
    {
        await using var bank = await Empty();
        using var call = new Caller(bank);

        var (status, body) = await call.Send("/paymenttypes");
        using var expected = JsonDocument.Parse(Canned("baseline/paymenttypes"));

        Assert.That(status, Is.EqualTo(200), body.GetRawText());
        Assert.That(MoneyTransfer(body), Is.EqualTo(MoneyTransfer(expected.RootElement)).And.Not.Empty);

        static List<string> MoneyTransfer(JsonElement types) =>
            [.. types.EnumerateArray().Where(type => type.GetProperty("name").GetString() == "Money Transfer").Select(type => type.GetProperty("id").GetRawText())];
    }

    [Test]
    public async Task A_withdrawal_that_was_booked_and_the_transaction_it_made_read_by_both_its_ids()
    {
        var (bank, _) = await BeforeTheBookings();
        await using var held = bank;

        await AssertSame(bank, Write("withdrawal", "600.50", Withdrawn), CannedWrite + "withdrawal", 200, Written);
        await AssertSame(bank, $"{Transactions}/external-id/{Withdrawn}", CannedLook + Withdrawn, 200, Transaction);
        await AssertSame(bank, "/savingsaccounts/1/transactions/1989", "bookings/savingsaccounts_1_transactions_1989", 200, Transaction);
    }

    [Test]
    public async Task A_deposit_that_was_booked_and_the_same_deposit_undone()
    {
        var (bank, account) = await BeforeTheBookings();
        await using var held = bank;
        bank.NextTransactionId = 1990;

        await AssertSame(bank, Write("deposit", "250.00", Undone), CannedWrite + "deposit", 200, Written);
        account.Undo(1990);
        await AssertSame(bank, $"{Transactions}/external-id/{Undone}", CannedLook + Undone, 200, Transaction);
    }

    [Test]
    public async Task The_refusals_of_a_write()
    {
        var (bank, account) = await BeforeTheBookings();
        await using var held = bank;
        account.Withdraw(600.50m, externalId: Withdrawn);

        await AssertSame(bank, Write("withdrawal", "99999999.00", Unused), CannedWrite + "withdrawal_lack-of-money.403", 403, Codes);
        await AssertSame(bank, Write("withdrawal", "600.50", Withdrawn), CannedWrite + "withdrawal_external-id-in-use.403", 403, Codes);
        bank.AnswerNextWriteWithConflict();
        await AssertSame(bank, Write("deposit", "1.00", Unused), CannedWrite + "deposit_conflict.409", 409, ["userMessageGlobalisationCode", "errors"]);
    }

    [Test]
    public async Task The_two_refusals_of_a_look()
    {
        var (bank, account) = await BeforeTheBookings();
        await using var held = bank;
        bank.AddAccount("99-0001-0000045-000", account.ProductId, id: 8);
        account.Withdraw(600.50m, externalId: Withdrawn);

        await AssertSame(bank, $"{Transactions}/external-id/{Unused}", CannedLook + Unused + ".404", 404, Codes);
        await AssertSame(
            bank, $"/savingsaccounts/external-id/99-0001-0000045-000/transactions/external-id/{Withdrawn}",
            $"bookings/savingsaccounts_external-id_99-0001-0000045-000_transactions_external-id_{Withdrawn}.404", 404, Codes);
    }

    // ---- What a backend refuses for ever, or for now (CH10 R9) ----

    private const string Unknown = "99-0001-0099999-000";
    private const string Closed = "99-0001-0000045-001";

    private static readonly string[] Refused = ["httpStatusCode", .. Codes];

    [TestCase("deposit")]
    [TestCase("withdrawal")]
    public async Task A_write_to_an_account_it_does_not_have(string command)
    {
        await using var bank = await Empty();
        bank.BusinessDate = new DateOnly(2026, 12, 6);

        await AssertSame(
            bank, Write(command, "1.00", Unused, Unknown),
            $"bookings/POST_savingsaccounts_external-id_{Unknown}_transactions_command={command}_unknown-account.404", 404, Refused);
    }

    [Test]
    public async Task The_look_through_an_account_it_does_not_have()
    {
        await using var bank = await Empty();

        await AssertSame(
            bank, $"/savingsaccounts/external-id/{Unknown}/transactions/external-id/{Unused}",
            $"bookings/savingsaccounts_external-id_{Unknown}_transactions_external-id_{Unused}.404", 404, Refused);
    }

    [TestCase("deposit")]
    [TestCase("withdrawal")]
    public async Task A_write_to_a_closed_account(string command)
    {
        await using var bank = await Empty();
        bank.BusinessDate = new DateOnly(2026, 12, 6);
        var account = bank.AddAccount(Closed, bank.AddProduct("SNZD", "NZD", 2, Deposits, id: 1));
        account.Deposit(5m);
        account.Close();

        await AssertSame(
            bank, Write(command, "1.00", Unused, Closed), $"bookings/POST_savingsaccounts_external-id_{Closed}_transactions_command={command}_closed.400", 400, Refused);

        Assert.That(account.Transactions, Has.Count.EqualTo(1), "nothing was booked");
    }

    [TestCase(AccountBlock.Both, "deposit", "blocked")]
    [TestCase(AccountBlock.Both, "withdrawal", "blocked")]
    [TestCase(AccountBlock.Debits, "withdrawal", "debits-blocked")]
    [TestCase(AccountBlock.Credits, "deposit", "credits-blocked")]
    public async Task A_write_to_a_blocked_account(AccountBlock block, string command, string name)
    {
        var (bank, account) = await BeforeTheBookings();
        await using var held = bank;
        account.Block(block);

        await AssertSame(bank, Write(command, "1.00", Unused), $"{CannedWrite}{command}_{name}.403", 403, Refused);
        Assert.That(account.Transactions, Has.Count.EqualTo(1), "nothing was booked");

        account.Unblock();
        await AssertSame(bank, Write(command, "1.00", Unused), CannedWrite + command, 200, ["officeId", "clientId", "savingsId"]);
        Assert.That(account.Transactions, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task A_transaction_with_the_generators_external_id_and_an_interest_posting_with_none()
    {
        await using var bank = await Empty();
        var product = bank.AddProduct("CNZD", "NZD", 2, Deposits, id: 3);
        var corporate = bank.AddAccount(Corporate, product, id: 1);
        var personal = bank.AddAccount("99-0001-0000045-000", product, id: 8);
        Book(bank, new(2026, 11, 1), 1, 1, () => corporate.Deposit(250_000m, externalId: "GEN-20261101-00105"));
        Book(bank, new(2026, 12, 1), 1279, 2232, () => personal.PostInterest(22.86m));

        await AssertSame(bank, "/savingsaccounts/1/transactions/1", "baseline/savingsaccounts_1_transactions_1", 200, Transaction);
        await AssertSame(bank, "/savingsaccounts/8/transactions/1279", "baseline/savingsaccounts_8_transactions_1279", 200, Transaction);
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

    private static Task AssertSame(Caller call, string path, string canned, int status, string[] members) =>
        AssertSame(call, caller => caller.Send(path), canned, status, members);

    private static async Task AssertSame(StandIn bank, Func<Caller, Task<(int, JsonElement)>> send, string canned, int status, string[] members)
    {
        using var call = new Caller(bank);
        await AssertSame(call, send, canned, status, members);
    }

    private static byte[] Canned(string name) => File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Canned", name + ".json"));

    private static async Task AssertSame(Caller call, Func<Caller, Task<(int, JsonElement)>> send, string canned, int status, string[] members)
    {
        var (answered, body) = await send(call);
        using var expected = JsonDocument.Parse(Canned(canned));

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
