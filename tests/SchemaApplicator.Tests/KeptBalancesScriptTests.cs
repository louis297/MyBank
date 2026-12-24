using MyBank.SchemaApplicator.Tests.Support;
using MyBank.Testing;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>CL7 R2: what the script of the balance rows does with the accounts that are there when it is applied.</summary>
public sealed class KeptBalancesScriptTests
{
    [Test]
    public async Task Each_account_that_was_there_before_the_script_has_a_balance_row_of_zero()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var before = ScriptSet.Carried.Where(script => script.Number <= 16).ToList();
        await Applying.RunAsync(database.Owner, new ScriptSet([.. before]), Logins.Real, FixedTime.Example);
        const string opened = "'2027-03-01', N'local', '2027-03-01T02:00:00+00:00'";
        await Sql.Execute(
            database.Core,
            "INSERT INTO core.Customer (CustomerNumber, CustomerKind, Name, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
            $"VALUES (N'C100001', N'person', N'Aroha Ngata', {opened}, N'customer-1')");
        foreach (var currency in new[] { "NZD", "USD" })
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
        }

        await Applying.RunAsync(database.Owner, ScriptSet.Carried, Logins.Real, FixedTime.Example);

        Assert.That(
            await Sql.Rows(
                database.Core,
                "SELECT a.AccountNumber, b.Currency, b.KeptBalance, b.LastLineNumber FROM core.Account AS a " +
                "LEFT JOIN core.AccountBalance AS b ON b.AccountId = a.AccountId ORDER BY a.AccountId"),
            Is.EqualTo(new[] { "A-NZD | NZD | 0.0000 | 0", "A-USD | USD | 0.0000 | 0" }));
    }
}
