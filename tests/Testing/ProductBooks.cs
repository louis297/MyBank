using System.Data;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using MyBank.Primitives;

namespace MyBank.Testing;

/// <summary>
/// The check of the products (PE1 R24), written once. A test that opens a product, changes rates or opens an account runs it on its database
/// after its own assertions, beside the check of the history (<see cref="BusinessDateHistory"/>), that of the ledger (<see cref="LedgerBooks"/>)
/// and that of the subledger (<see cref="SubledgerBooks"/>).
/// </summary>
public static partial class ProductBooks
{
    private const int MostTiers = 10;

    /// <summary>
    /// What is wrong with the products and their rates that the database does not refuse, each as one line that names the product, or nothing. A
    /// product was opened no earlier than its GL account and no later than the business date. One that pays interest names a word of the form
    /// as its day count, and has a first rate set, set on the date of its opening. The numbers of its rate sets run from 1 with no gap, in the
    /// order in which they were set, and none was set after the business date. A rate set has 1 to 10 tiers, at places from 1 with no gap,
    /// each beginning above the one before it, at an amount that its currency can hold. An account that has a product was opened no earlier than it,
    /// and a line that says otherwise names the account.
    /// </summary>
    /// <remarks>It reads the tables itself, in one SNAPSHOT transaction, and not through the code that it checks.</remarks>
    public static async Task<IReadOnlyList<string>> Problems(TestDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        await using var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Snapshot);

        var businessDate = (await Rows("SELECT MAX(BusinessDate) FROM core.BusinessDateChange", row => row.IsDBNull(0) ? DateOnly.MinValue : Date(row, 0), connection, transaction)).Single();
        var products = await Rows(
            "SELECT product.ProductCode, product.PaysInterest, product.DayCount, product.OpenedOn, its.GlAccountNumber, its.OpenedOn " +
            "FROM core.Product AS product INNER JOIN core.GlAccount AS its ON its.GlAccountNumber = product.GlAccountNumber ORDER BY product.ProductCode",
            row => new Product(row.GetString(0), row.GetBoolean(1), row.IsDBNull(2) ? null : row.GetString(2), Date(row, 3), row.GetString(4), Date(row, 5)),
            connection,
            transaction);
        var rateSets = (await Rows(
            "SELECT ProductCode, RateSetNumber, SetOn FROM core.RateSet ORDER BY ProductCode, RateSetNumber",
            row => new RateSet(row.GetString(0), row.GetInt32(1), Date(row, 2)),
            connection,
            transaction)).ToLookup(rateSet => rateSet.ProductCode);
        var tiers = (await Rows(
            "SELECT ProductCode, RateSetNumber, Place, Currency, FromAmount FROM core.RateTier ORDER BY ProductCode, RateSetNumber, Place",
            row => new Tier(row.GetString(0), row.GetInt32(1), row.GetInt32(2), row.GetString(3), row.GetDecimal(4)),
            connection,
            transaction)).ToLookup(tier => (tier.ProductCode, tier.RateSetNumber));

        var accounts = await Rows(
            "SELECT account.AccountNumber, account.OpenedOn, product.ProductCode, product.OpenedOn " +
            "FROM core.Account AS account INNER JOIN core.Product AS product ON product.ProductCode = account.ProductCode " +
            "WHERE account.OpenedOn < product.OpenedOn ORDER BY account.AccountId",
            row => Invariant($"the account {row.GetString(0)}: it was opened on {Date(row, 1):yyyy-MM-dd}, and its product {row.GetString(2)} on {Date(row, 3):yyyy-MM-dd}."),
            connection,
            transaction);

        return
        [
            .. products.SelectMany(product => OfAProduct(product, businessDate)
                .Concat(OfItsRateSets(product, [.. rateSets[product.Code]], businessDate))
                .Concat(rateSets[product.Code].SelectMany(rateSet => OfItsTiers(rateSet.Number, [.. tiers[(product.Code, rateSet.Number)]])))
                .Select(problem => $"the product {product.Code}: {problem}")),
            .. accounts.Take(0),
        ];
    }

    private static IEnumerable<string> OfAProduct(Product product, DateOnly businessDate)
    {
        if (product.OpenedOn < product.GlAccountOpenedOn)
        {
            yield return Invariant($"it was opened on {product.OpenedOn:yyyy-MM-dd}, and its GL account {product.GlAccountNumber} on {product.GlAccountOpenedOn:yyyy-MM-dd}.");
        }

        if (product.OpenedOn > businessDate)
        {
            yield return Invariant($"it was opened on {product.OpenedOn:yyyy-MM-dd}, and the business date is {businessDate:yyyy-MM-dd}.");
        }

        if (product.DayCount is { } word && !WordOfADayCount().IsMatch(word))
        {
            yield return $"its day count is {word}, which is no word of one.";
        }
    }

    private static IEnumerable<string> OfItsRateSets(Product product, IReadOnlyList<RateSet> rateSets, DateOnly businessDate)
    {
        if (product.PaysInterest && rateSets.FirstOrDefault() is not { Number: 1 })
        {
            yield return "it pays interest, and has no rate set 1.";
        }

        if (rateSets.FirstOrDefault() is { Number: 1 } first && first.SetOn != product.OpenedOn)
        {
            yield return Invariant($"its rate set 1 was set on {first.SetOn:yyyy-MM-dd}, and it was opened on {product.OpenedOn:yyyy-MM-dd}.");
        }

        if (!rateSets.Select(rateSet => rateSet.Number).SequenceEqual(Enumerable.Range(1, rateSets.Count)))
        {
            yield return $"the numbers of its rate sets are {string.Join(", ", rateSets.Select(rateSet => rateSet.Number))}.";
        }

        foreach (var (before, after) in rateSets.Zip(rateSets.Skip(1)).Where(pair => pair.Second.SetOn < pair.First.SetOn))
        {
            yield return Invariant($"its rate set {after.Number} was set on {after.SetOn:yyyy-MM-dd}, and the rate set {before.Number} on {before.SetOn:yyyy-MM-dd}.");
        }

        foreach (var rateSet in rateSets.Where(rateSet => rateSet.SetOn > businessDate))
        {
            yield return Invariant($"its rate set {rateSet.Number} was set on {rateSet.SetOn:yyyy-MM-dd}, and the business date is {businessDate:yyyy-MM-dd}.");
        }
    }

    private static IEnumerable<string> OfItsTiers(int rateSet, IReadOnlyList<Tier> tiers)
    {
        if (tiers.Count is 0 or > MostTiers)
        {
            yield return $"its rate set {rateSet} has {tiers.Count} tiers.";
        }

        if (!tiers.Select(tier => tier.Place).SequenceEqual(Enumerable.Range(1, tiers.Count)))
        {
            yield return $"the places of the tiers of its rate set {rateSet} are {string.Join(", ", tiers.Select(tier => tier.Place))}.";
        }

        foreach (var (before, after) in tiers.Zip(tiers.Skip(1)).Where(pair => pair.Second.From <= pair.First.From))
        {
            yield return Invariant($"the tier {after.Place} of its rate set {rateSet} begins at {after.From:0.####}, and the tier {before.Place} at {before.From:0.####}.");
        }

        foreach (var tier in tiers.Where(tier => !Money.TryOf(tier.From, Currency.FromCode(tier.Currency), out _)))
        {
            yield return Invariant($"the tier {tier.Place} of its rate set {rateSet} begins at {tier.From:0.####}, which is no amount in {tier.Currency}.");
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

    private static DateOnly Date(SqlDataReader row, int column) => row.GetFieldValue<DateOnly>(column);

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    [GeneratedRegex("^[a-z0-9]{1,20}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex WordOfADayCount();

    private sealed record Product(string Code, bool PaysInterest, string? DayCount, DateOnly OpenedOn, string GlAccountNumber, DateOnly GlAccountOpenedOn);

    private sealed record RateSet(string ProductCode, int Number, DateOnly SetOn);

    /// <param name="ProductCode">The product of its rate set.</param>
    /// <param name="RateSetNumber">The number of its rate set.</param>
    /// <param name="Place">Its place in it.</param>
    /// <param name="Currency">The code of the currency of its amount.</param>
    /// <param name="From">The balance from which it begins.</param>
    private sealed record Tier(string ProductCode, int RateSetNumber, int Place, string Currency, decimal From);
}
