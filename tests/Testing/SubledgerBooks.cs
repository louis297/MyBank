using System.Data;
using Microsoft.Data.SqlClient;

namespace MyBank.Testing;

/// <summary>
/// The check of the subledger (CL7 R24, CL4 R16, ADR 0008 points 40 and 50), written once. A test that posts runs it on its database after its own
/// assertions, beside the check of the ledger (<see cref="LedgerBooks"/>) and that of the history (<see cref="BusinessDateHistory"/>). Only a
/// test of the engine that gives a line an account of its own making leaves it out.
/// </summary>
public static class SubledgerBooks
{
    /// <summary>
    /// What is wrong with the balance rows and with the lines that name an account, each as one line that names the account or the GL
    /// account, or nothing. Each account has a balance row; each line that names an account names one that is there, against the GL
    /// account that it stands under, and counts from no day before it was opened; the line numbers of an account run from 1 with no gap, and its last line number is their number; its
    /// kept balance is the credits less the debits of its lines; and the kept balances of the accounts under a GL account add up to its
    /// balance.
    /// </summary>
    /// <remarks>It reads the tables itself, in one SNAPSHOT transaction, and not through the code that it checks.</remarks>
    public static async Task<IReadOnlyList<string>> Problems(TestDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        await using var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Snapshot);

        var accounts = await Rows(
            "SELECT account.AccountId, account.AccountNumber, account.GlAccountNumber, account.OpenedOn, balance.KeptBalance, balance.LastLineNumber " +
            "FROM core.Account AS account LEFT JOIN core.AccountBalance AS balance ON balance.AccountId = account.AccountId ORDER BY account.AccountId",
            row => new Account(
                row.GetInt64(0),
                row.GetString(1),
                row.GetString(2),
                row.GetFieldValue<DateOnly>(3),
                row.IsDBNull(4) ? null : new Balance(row.GetDecimal(4), row.GetInt64(5))),
            connection,
            transaction);
        var lines = (await Rows(
            "SELECT line.AccountId, line.LineNumber, its.GlAccountNumber, IIF(line.Side = N'credit', line.Amount, -line.Amount), posting.ValueDate " +
            "FROM core.PostingLine AS line INNER JOIN core.GlAccount AS its ON its.GlAccountId = line.GlAccountId " +
            "INNER JOIN core.Posting AS posting ON posting.PostingId = line.PostingId WHERE line.AccountId IS NOT NULL ORDER BY line.LineNumber",
            row => new Line(row.GetInt64(0), row.GetInt64(1), row.GetString(2), row.GetDecimal(3), row.GetFieldValue<DateOnly>(4)),
            connection,
            transaction)).ToLookup(line => line.AccountId);

        // The balance is added up from every line against the GL account, also one that would name no account.
        var glAccounts = await Rows(
            "SELECT its.GlAccountNumber, COALESCE(SUM(IIF(line.Side = N'credit', line.Amount, -line.Amount)), 0) " +
            "FROM core.GlAccount AS its LEFT JOIN core.PostingLine AS line ON line.GlAccountId = its.GlAccountId WHERE its.HasSubledger = 1 GROUP BY its.GlAccountNumber",
            row => (Number: row.GetString(0), Balance: row.GetDecimal(1)),
            connection,
            transaction);

        var problems = accounts.SelectMany(account => OfAnAccount(account, [.. lines[account.Id]]).Select(problem => $"the account {account.Number}: {problem}")).ToList();
        var ids = accounts.Select(account => account.Id).ToHashSet();
        problems.AddRange(lines.Where(its => !ids.Contains(its.Key)).Select(its => Invariant($"the account with the id {its.Key}: {its.Count()} lines name it, and there is no such account.")));
        foreach (var (number, balance) in glAccounts)
        {
            var kept = accounts.Where(account => account.GlAccountNumber == number).Sum(account => account.Balance?.Kept ?? 0);
            if (kept != balance)
            {
                problems.Add(Invariant($"the GL account {number}: its balance is {balance:0.####}, and the kept balances under it add up to {kept:0.####}."));
            }
        }

        return problems;
    }

    private static IEnumerable<string> OfAnAccount(Account account, IReadOnlyList<Line> lines)
    {
        foreach (var line in lines.Where(line => line.GlAccountNumber != account.GlAccountNumber))
        {
            yield return Invariant($"its line {line.Number} is against the GL account {line.GlAccountNumber}, and it stands under {account.GlAccountNumber}.");
        }

        foreach (var line in lines.Where(line => line.ValueDate < account.OpenedOn))
        {
            yield return Invariant($"its line {line.Number} counts from {line.ValueDate:yyyy-MM-dd}, and it was opened on {account.OpenedOn:yyyy-MM-dd}.");
        }

        if (!lines.Select(line => line.Number).SequenceEqual(Enumerable.Range(1, lines.Count).Select(number => (long)number)))
        {
            yield return $"its line numbers are {string.Join(", ", lines.Select(line => line.Number))}.";
        }

        if (account.Balance is not { } balance)
        {
            yield return "it has no balance row.";
            yield break;
        }

        if (balance.LastLineNumber != lines.Count)
        {
            yield return Invariant($"its last line number is {balance.LastLineNumber}, and {lines.Count} lines name it.");
        }

        var sum = lines.Sum(line => line.Raises);
        if (balance.Kept != sum)
        {
            yield return Invariant($"its kept balance is {balance.Kept:0.####}, and its lines add up to {sum:0.####}.");
        }
    }

    private static async Task<List<T>> Rows<T>(string query, Func<SqlDataReader, T> read, SqlConnection connection, SqlTransaction transaction)
    {
        await using var command = new SqlCommand(query, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<T>();
        while (await reader.ReadAsync())
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    private sealed record Account(long Id, string Number, string GlAccountNumber, DateOnly OpenedOn, Balance? Balance);

    private sealed record Balance(decimal Kept, long LastLineNumber);

    /// <param name="AccountId">The account that it names.</param>
    /// <param name="Number">Its line number.</param>
    /// <param name="GlAccountNumber">The GL account that it is against.</param>
    /// <param name="Raises">What it raises the balance of the account by: its amount, and below zero for a debit.</param>
    /// <param name="ValueDate">The value date of its posting.</param>
    private sealed record Line(long AccountId, long Number, string GlAccountNumber, decimal Raises, DateOnly ValueDate);
}
