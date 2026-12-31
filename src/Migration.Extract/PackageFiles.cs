namespace MyBank.Migration.Extract;

/// <summary>MG9 R9: the names of the files of a package.</summary>
internal static class PackageFile
{
    public const string Accounts = "accounts.jsonl";
    public const string Cleansing = "cleansing.txt";
    public const string Customers = "customers.jsonl";
    public const string GlBalances = "gl-balances.jsonl";
    public const string Products = "products.jsonl";
}

/// <summary>
/// MG9 R9 to R14: the files of a package, as bytes. The lines of a data file are in the ordinal order of their text, so the same
/// input gives the same bytes.
/// </summary>
internal static class PackageFiles
{
    public static IReadOnlyList<WrittenFile> Of(Transformed.Brought brought) =>
    [
        WrittenFile.Of(PackageFile.Accounts, brought.Accounts.Select(PackageRecords.Account)),
        WrittenFile.InThisOrder(PackageFile.Cleansing, CleansingReport.Of(brought.Rules)),
        WrittenFile.Of(PackageFile.Customers, brought.Customers.Select(PackageRecords.Customer)),
        WrittenFile.Of(PackageFile.GlBalances, brought.GlBalances.Select(PackageRecords.GlBalance)),
        WrittenFile.Of(PackageFile.Products, brought.Products.Select(PackageRecords.Product)),
    ];
}

/// <summary>MG9 R10 to R14: the records of the data files, one method for each kind, with the members of the kind's table in its order.</summary>
internal static class PackageRecords
{
    public static JsonLine Customer(BroughtCustomer customer) => new JsonLine()
        .Text("customerNumber", customer.Number)
        .Text("kind", customer.Kind)
        .Text("name", customer.Name)
        .Object("taxData", customer.TaxData is { } taxData
            ? new JsonLine().Text("taxNumber", taxData.TaxNumber).Text("chosenRate", AmountOrNull(taxData.ChosenRate)).Flag("exempt", false)
            : null);

    public static JsonLine Account(BroughtAccount account) => new JsonLine()
        .Text("accountNumber", account.Number)
        .Text("customerNumber", account.Customer)
        .Text("productCode", account.ProductCode)
        .Text("currency", account.Currency)
        .Text("firstOpenedOn", Member.Written(account.FirstOpenedOn))
        .Text("unusedSince", Member.Written(account.UnusedSince))
        .Text("balance", Amount(account.Balance))
        .Text("openingAccruedInterest", Amount(account.OpeningAccruedInterest))
        .Object("freeze", account.Freeze is { } freeze ? new JsonLine().Text("blocks", freeze.Blocks).Text("statedReason", freeze.StatedReason) : null)
        .Array("holds", account.Holds.Select(hold => new JsonLine().Text("amount", Amount(hold.Amount)).Text("statedReason", hold.StatedReason)));

    public static JsonLine GlBalance(GlBalance balance) => new JsonLine()
        .Text("glAccountNumber", balance.GlAccountNumber)
        .Text("type", balance.Type)
        .Text("currency", balance.Currency)
        .Text("balance", Amount(balance.Balance));

    public static JsonLine Product(NamedProduct product) => new JsonLine()
        .Text("productCode", product.ProductCode)
        .Text("currency", product.Currency)
        .Text("rate", AmountOrNull(product.Rate));

    /// <summary>An amount in a package (MG9, "Rules"): the form that a data profile writes one in.</summary>
    private static string Amount(decimal amount) => ReadAmount.Plain(amount);

    private static string? AmountOrNull(decimal? amount) => amount is { } value ? Amount(value) : null;
}
