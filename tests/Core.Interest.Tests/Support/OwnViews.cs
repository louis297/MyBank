using System.Globalization;
using Microsoft.Data.SqlClient;
using MyBank.Core.Interest.Protection.Domain;
using MyBank.Testing;
using static MyBank.Core.Interest.Tests.Support.WholeNumbers;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>
/// The single customer views as the tests work them out themselves (PE7 R14): from the posting lines, the accruals and the interest adjustments, which are read
/// as the module login, and in whole numbers. It shares nothing with the code of the bank, and nothing with a protection rule: how a scheme counts is written
/// down by the test.
/// </summary>
internal static class OwnViews
{
    /// <summary>What a test says of a scheme.</summary>
    /// <param name="Currency">The currency that it protects.</param>
    /// <param name="Limit">Its limit, in cents.</param>
    /// <param name="InterestCounts">Whether accrued interest counts.</param>
    /// <param name="Otherwise">The reason of an account in another currency.</param>
    public sealed record Scheme(string Currency, long Limit, bool InterestCounts, string Otherwise);

    /// <summary>The balance of each account that is not closed is what its lines add up to. What it has accrued is every accrual and every adjustment from the date of its last interest payment or write-off on.</summary>
    private const string OfEveryAccount =
        "SELECT customer.CustomerNumber, account.AccountNumber, account.Currency, " +
        "(SELECT COALESCE(SUM(IIF(line.Side = N'credit', line.Amount, -line.Amount)), 0) FROM core.PostingLine AS line WHERE line.AccountId = account.AccountId), " +
        "(SELECT COALESCE(SUM(accrual.Amount), 0) FROM core.Accrual AS accrual WHERE accrual.AccountId = account.AccountId AND accrual.BusinessDate >= last.Date) + " +
        "(SELECT COALESCE(SUM(its.Amount), 0) FROM core.InterestAdjustment AS its WHERE its.AccountId = account.AccountId AND its.BusinessDate >= last.Date) " +
        "FROM core.Customer AS customer " +
        "LEFT JOIN core.Account AS account ON account.CustomerNumber = customer.CustomerNumber " +
        "AND NOT EXISTS (SELECT 1 FROM core.AccountStateChange AS change WHERE change.AccountId = account.AccountId AND change.ToState = N'closed') " +
        "OUTER APPLY (SELECT COALESCE(MAX(ended.BusinessDate), '0001-01-01') AS Date FROM (" +
        "SELECT BusinessDate FROM core.InterestPayment WHERE AccountId = account.AccountId UNION ALL SELECT BusinessDate FROM core.InterestWriteOff WHERE AccountId = account.AccountId) AS ended) AS last " +
        "ORDER BY customer.CustomerNumber, account.AccountId";

    /// <summary>The view of every customer by a scheme, each as one line, in the order of the customer numbers.</summary>
    public static async Task<IReadOnlyList<string>> Of(TestDatabase database, Scheme scheme)
    {
        await using var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        await using var command = new SqlCommand(OfEveryAccount, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var views = new List<(string Customer, List<string> Accounts, long Total)>();
        while (await reader.ReadAsync())
        {
            var customer = reader.GetString(0);
            if (views.Count == 0 || views[^1].Customer != customer)
            {
                views.Add((customer, [], 0));
            }

            if (reader.IsDBNull(1))
            {
                continue;
            }

            var (account, view) = (reader.GetString(1), views[^1]);
            if (reader.GetString(2) != scheme.Currency)
            {
                view.Accounts.Add($"{account} {scheme.Otherwise}");
                continue;
            }

            var (balance, accrued) = ((long)(reader.GetDecimal(3) * 100m), (long)(reader.GetDecimal(4) * 100_000_000m));
            var (principal, interest) = (Math.Max(balance, 0), scheme.InterestCounts && accrued > 0 ? Cents(accrued) : 0);
            view.Accounts.Add($"{account} {Written(principal)} + {Written(interest)}");
            views[^1] = view with { Total = view.Total + principal + interest };
        }

        return [.. views.Select(view => Line(
            view.Customer, view.Accounts, Written(view.Total), Written(Math.Min(view.Total, scheme.Limit)), Written(Math.Max(view.Total - scheme.Limit, 0)), scheme.Currency))];
    }

    /// <summary>A view that the bank made, as such a line.</summary>
    public static string Of(SingleCustomerView view) => Line(
        view.Customer.Value,
        view.Accounts.Select(its => its.Deposit switch
        {
            DepositOfAnAccount.Protected deposit => $"{its.Account.Number} {deposit.Principal} + {deposit.Interest}",
            DepositOfAnAccount.NotProtected not => $"{its.Account.Number} {not.Reason}",
            _ => its.Account.Number.Value,
        }),
        view.Total.ToString(),
        view.Cover.ToString(),
        view.Excess.ToString(),
        view.Total.Currency.Code);

    private static string Line(string customer, IEnumerable<string> accounts, string total, string cover, string excess, string currency) =>
        $"{customer}: {string.Join(", ", accounts)}: {total} = {cover} + {excess} {currency}";

    private static string Written(long cents) => string.Create(CultureInfo.InvariantCulture, $"{cents / 100}.{cents % 100:D2}");
}
