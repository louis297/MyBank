using MyBank.SchemaApplicator.Tests.Support;
using MyBank.Testing;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>PE5 R1: what the script of the date since which an account is unused does with the balance rows that are there when it is applied.</summary>
public sealed class UnusedSinceScriptTests
{
    [Test]
    public async Task Each_balance_row_that_was_there_before_the_script_has_the_latest_of_its_opening_and_its_last_change_to_open()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var before = ScriptSet.Carried.Where(script => script.Number <= 28).ToList();
        await Applying.RunAsync(database.Owner, new ScriptSet([.. before]), Logins.Real, FixedTime.Example);
        const string opened = "'2026-11-01', N'local', '2026-11-01T02:00:00+00:00'";
        await Sql.Execute(
            database.Core,
            "INSERT INTO core.Customer (CustomerNumber, CustomerKind, Name, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
            $"VALUES (N'C100001', N'person', N'Aroha Ngata', {opened}, N'customer-1')");
        await Sql.Execute(database.Core, $"INSERT INTO core.LedgerCurrency (Currency, KeptOn, KeptBy, KeptAt) VALUES ('NZD', {opened})");
        await Sql.Execute(
            database.Core,
            "INSERT INTO core.GlAccount (GlAccountNumber, Name, GlAccountType, Currency, HasSubledger, OpenedOn, OpenedBy, OpenedAt) " +
            $"VALUES (N'2010-NZD', N'Customer deposits', N'liability', 'NZD', 1, {opened})");
        foreach (var (account, on, state) in new[] { ("A-1", "2026-11-01", "open"), ("A-2", "2026-11-01", "open"), ("A-3", "2026-11-05", "dormant") })
        {
            await Sql.Execute(
                database.Core,
                "INSERT INTO core.Account (AccountNumber, CustomerNumber, Currency, GlAccountNumber, HasSubledger, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
                $"VALUES (N'{account}', N'C100001', 'NZD', N'2010-NZD', 1, '{on}', N'local', '{on}T02:00:00+00:00', N'account-{account}')");
            await Sql.Execute(
                database.Core,
                "INSERT INTO core.AccountBalance (AccountId, Currency, KeptBalance, LastLineNumber, AmountOnHold, AccountState) " +
                $"SELECT AccountId, Currency, 0, 0, 0, N'{state}' FROM core.Account WHERE AccountNumber = N'{account}'");
        }

        foreach (var (account, from, to, on) in new[]
        {
            ("A-2", "open", "dormant", "2026-11-05"), ("A-2", "dormant", "open", "2026-11-09"), ("A-2", "open", "dormant", "2026-11-20"), ("A-2", "dormant", "open", "2026-12-02"),
            ("A-3", "open", "dormant", "2026-11-20"),
        })
        {
            await Sql.Execute(
                database.Core,
                "INSERT INTO core.AccountStateChange (AccountId, FromState, ToState, Reason, ChangedOn, ChangedBy, ChangedAt, RequestId) " +
                $"SELECT AccountId, N'{from}', N'{to}', N'Test change', '{on}', N'local', '2026-12-26T02:00:00+00:00', N'change-{account}-{on}' FROM core.Account WHERE AccountNumber = N'{account}'");
        }

        await Applying.RunAsync(database.Owner, ScriptSet.Carried, Logins.Real, FixedTime.Example);

        Assert.That(
            await Sql.Rows(
                database.Core,
                "SELECT account.AccountNumber, CONVERT(nvarchar(10), its.UnusedSince, 23) FROM core.AccountBalance AS its " +
                "INNER JOIN core.Account AS account ON account.AccountId = its.AccountId ORDER BY its.AccountId"),
            Is.EqualTo(new[] { "A-1 | 2026-11-01", "A-2 | 2026-12-02", "A-3 | 2026-11-05" }));
        Assert.That(
            await Sql.Rows(database.Owner, "SELECT name FROM sys.default_constraints WHERE parent_object_id = OBJECT_ID(N'core.AccountBalance')"),
            Is.Empty);
    }
}
