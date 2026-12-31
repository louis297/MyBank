using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract;

/// <summary>MG9 R9: the names of the six files of a package.</summary>
internal static class PackageFile
{
    public const string Accounts = "accounts.jsonl";
    public const string Cleansing = "cleansing.txt";
    public const string Control = "control.json";
    public const string Customers = "customers.jsonl";
    public const string GlBalances = "gl-balances.jsonl";
    public const string Products = "products.jsonl";
}

/// <summary>
/// MG9 R4 and R9 to R17: a package, as bytes: the four data files, the cleansing report, and the control file. The lines of a data
/// file are in the ordinal order of their text, and nothing here holds a time, a name of a machine or a path, so the same input gives
/// the same bytes.
/// </summary>
internal sealed class PackageFiles
{
    /// <summary>The number of the form: a change to a file, a member, a line of the cleansing report or a control total changes it.</summary>
    private const int Form = 1;

    private PackageFiles(IReadOnlyList<WrittenFile> data, IReadOnlyList<WrittenFile> all, WrittenFile control) => (Data, All, Control) = (data, all, control);

    /// <summary>The four data files, in the ordinal order of their names.</summary>
    public IReadOnlyList<WrittenFile> Data { get; }

    /// <summary>Every file, the control file last: a folder without it is no package.</summary>
    public IReadOnlyList<WrittenFile> All { get; }

    /// <summary>The control file, whose SHA-256 names the package.</summary>
    public WrittenFile Control { get; }

    /// <summary>
    /// What the transform gave, with the control file over it. Here alone the figures of the control report stand beside what was
    /// extracted, and nothing sets the one against the other (R24).
    /// </summary>
    public static PackageFiles Of(Transformed.Brought brought, BatchNumber batchNumber, ExtractAsRead extract, string controlReport, JsonLine controlTotals)
    {
        WrittenFile[] data =
        [
            WrittenFile.Of(PackageFile.Accounts, brought.Accounts.Select(PackageRecords.Account)),
            WrittenFile.Of(PackageFile.Customers, brought.Customers.Select(PackageRecords.Customer)),
            WrittenFile.Of(PackageFile.GlBalances, brought.GlBalances.Select(PackageRecords.GlBalance)),
            WrittenFile.Of(PackageFile.Products, brought.Products.Select(PackageRecords.Product)),
        ];
        WrittenFile[] named = [.. data.Append(WrittenFile.InThisOrder(PackageFile.Cleansing, CleansingReport.Of(brought.Rules))).OrderBy(file => file.Name, StringComparer.Ordinal)];
        var control = new JsonLine()
            .Whole("form", Form)
            .Whole("batchNumber", batchNumber.Value)
            .Text("asAt", Member.Written(extract.AsAt))
            .Text("extract", extract.ManifestSha256)
            .Text("controlReport", controlReport)
            .Array("files", named.Select(file => file.Described()))
            .Object("controlTotals", controlTotals);
        var controlFile = WrittenFile.InThisOrder(PackageFile.Control, [control.ToString()]);
        return new PackageFiles(data, [.. named, controlFile], controlFile);
    }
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
