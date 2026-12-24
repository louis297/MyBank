using MyBank.SchemaApplicator.Tests.Support;
using MyBank.Testing;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>CL5 R1: what the script of the holds, the account freezes and the account states does with the balance rows that are there when it is applied.</summary>
public sealed class HoldsScriptTests
{
    [Test]
    public async Task Each_balance_row_that_was_there_before_the_script_is_open_with_nothing_on_hold_and_no_freeze()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var before = ScriptSet.Carried.Where(script => script.Number <= 17).ToList();
        await Applying.RunAsync(database.Owner, new ScriptSet([.. before]), Logins.Real, FixedTime.Example);
        const string opened = "'2027-03-01', N'local', '2027-03-01T02:00:00+00:00'";
        await Sql.Execute(
            database.Core,
            "INSERT INTO core.Customer (CustomerNumber, CustomerKind, Name, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
            $"VALUES (N'C100001', N'person', N'Aroha Ngata', {opened}, N'customer-1')");
        foreach (var (currency, kept, last) in new[] { ("NZD", 75, 1), ("USD", 0, 0) })
        {
            await Sql.Execute(database.Core, $"INSERT INTO core.LedgerCurrency (Currency, KeptOn, KeptBy, KeptAt) VALUES ('{currency}', {opened})");
            await Sql.Execute(
                database.Core,
                "INSERT INTO core.GlAccount (GlAccountNumber, Name, GlAccountType, Currency, HasSubledger, OpenedOn, OpenedBy, OpenedAt) " +
                $"VALUES (N'2010-{currency}', N'Customer deposits', N'liability', '{currency}', 1, {opened})");
            await Sql.Execute(
                database.Core,
                "INSERT INTO core.Account (AccountNumber, CustomerNumber, Currency, GlAccountNumber, HasSubledger, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
                $"VALUES (N'A-{currency}', N'C100001', '{currency}', N'2010-{currency}', 1, {opened}, N'account-{currency}')");
            await Sql.Execute(
                database.Core,
                "INSERT INTO core.AccountBalance (AccountId, Currency, KeptBalance, LastLineNumber) " +
                $"SELECT AccountId, Currency, {kept}, {last} FROM core.Account WHERE AccountNumber = N'A-{currency}'");
        }

        await Applying.RunAsync(database.Owner, ScriptSet.Carried, Logins.Real, FixedTime.Example);

        Assert.That(
            await Sql.Rows(
                database.Core,
                "SELECT account.AccountNumber, its.Currency, its.KeptBalance, its.LastLineNumber, its.AmountOnHold, its.AccountState, " +
                "COALESCE(CONVERT(nvarchar(20), its.AccountFreezeId), N'no freeze'), COALESCE(its.FreezeBlocks, N'blocks nothing') " +
                "FROM core.AccountBalance AS its INNER JOIN core.Account AS account ON account.AccountId = its.AccountId ORDER BY its.AccountId"),
            Is.EqualTo(new[] { "A-NZD | NZD | 75.0000 | 1 | 0.0000 | open | no freeze | blocks nothing", "A-USD | USD | 0.0000 | 0 | 0.0000 | open | no freeze | blocks nothing" }));
        Assert.That(
            await Sql.Rows(database.Owner, "SELECT name FROM sys.default_constraints WHERE parent_object_id = OBJECT_ID(N'core.AccountBalance')"),
            Is.Empty);
    }
}
