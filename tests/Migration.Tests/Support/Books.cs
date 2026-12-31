using System.Globalization;
using Microsoft.Data.SqlClient;

namespace MyBank.Migration.Tests.Support;

/// <summary>
/// MG5 R37: everything that a load leaves in a core, one line for each customer, tax data record, account, hold, account freeze, posting and record of a batch, by
/// the numbers of the bank and with no id and no time, so that the books of two cores can be held to each other.
/// </summary>
internal static class Books
{
    /// <summary>One query for each kind of line. A column that is null is left out of the line.</summary>
    private const string Text = """
        SELECT 'customer', c.CustomerNumber, c.CustomerKind, c.Name, c.OpenedOn, c.OpenedBy, c.RequestId, t.BatchNumber
        FROM core.Customer c LEFT JOIN core.CustomerTakenOn t ON t.CustomerNumber = c.CustomerNumber;
        SELECT 'tax-data', CustomerNumber, TaxDataNumber, HoldsFrom, TaxNumber, ISNULL(CONVERT(nvarchar(10), ChosenRate), N'none'), Exempt, SetOn, SetBy, RequestId
        FROM core.CustomerTaxData;
        SELECT 'account', a.AccountNumber, a.CustomerNumber, a.ProductCode, a.Currency, a.OpenedOn, a.OpenedBy, b.KeptBalance, b.AmountOnHold, b.AccountState, b.LastLineNumber,
            b.UnusedSince, t.BatchNumber, t.AsAt, t.FirstOpenedOn, t.UnusedSince, ISNULL(CONVERT(nvarchar(30), o.Amount), N'none'), ISNULL(CONVERT(nvarchar(30), i.Amount), N'none'), i.AccruedThrough
        FROM core.Account a
            JOIN core.AccountBalance b ON b.AccountId = a.AccountId
            LEFT JOIN core.AccountTakenOn t ON t.AccountId = a.AccountId
            LEFT JOIN core.OpeningAccruedInterest o ON o.AccountId = a.AccountId
            LEFT JOIN core.AccruedInterest i ON i.AccountId = a.AccountId;
        SELECT 'hold', a.AccountNumber, ROW_NUMBER() OVER (PARTITION BY h.AccountId ORDER BY h.HoldId), h.Amount, h.Reason, h.PlacedOn, h.PlacedBy
        FROM core.Hold h JOIN core.Account a ON a.AccountId = h.AccountId;
        SELECT 'freeze', a.AccountNumber, f.Blocks, f.Reason, f.PlacedOn, f.PlacedBy
        FROM core.AccountFreeze f JOIN core.Account a ON a.AccountId = f.AccountId;
        SELECT 'posting', p.PostingKind, p.BookingDate, p.ValueDate, p.AskedBy,
            (SELECT STRING_AGG(CONCAT(l.Side, ' ', g.GlAccountNumber, ' ', l.Amount, ' ', a.AccountNumber), ', ') WITHIN GROUP (ORDER BY l.Place)
             FROM core.PostingLine l JOIN core.GlAccount g ON g.GlAccountId = l.GlAccountId LEFT JOIN core.Account a ON a.AccountId = l.AccountId WHERE l.PostingId = p.PostingId)
        FROM core.Posting p;
        SELECT 'batch', b.BatchNumber, b.Package, b.AsAt, b.BegunOn, b.BegunBy, ISNULL(CONVERT(nvarchar(10), e.EndedOn), N'has not ended'), e.EndedBy
        FROM core.BatchBegun b LEFT JOIN core.BatchEnded e ON e.BatchNumber = b.BatchNumber
        """;

    /// <summary>The books of a core, in ordinal order.</summary>
    public static async Task<IReadOnlyList<string>> Of(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(Text, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var lines = new List<string>();
        do
        {
            while (await reader.ReadAsync())
            {
                lines.Add(string.Join(" | ", Enumerable.Range(0, reader.FieldCount).Where(column => !reader.IsDBNull(column)).Select(column => TextOf(reader.GetValue(column)))));
            }
        }
        while (await reader.NextResultAsync());

        return [.. lines.Order(StringComparer.Ordinal)];
    }

    private static string TextOf(object value) => value switch
    {
        DateTime date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        bool flag => flag ? "1" : "0",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
    };
}
