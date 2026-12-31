namespace MyBank.Migration.Extract;

/// <summary>MG9 R9: the names of the files of a package.</summary>
internal static class PackageFile
{
    public const string Customers = "customers.jsonl";
}

/// <summary>
/// MG9 R9 to R14: the files of a package, as bytes. The lines of a data file are in the ordinal order of their text, so the same
/// input gives the same bytes.
/// </summary>
internal static class PackageFiles
{
    public static IReadOnlyList<WrittenFile> Of(Transformed.Brought brought) => [WrittenFile.Of(PackageFile.Customers, brought.Customers.Select(PackageRecords.Customer))];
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

    /// <summary>An amount in a package (MG9, "Rules"): the form that a data profile writes one in.</summary>
    private static string Amount(decimal amount) => ReadAmount.Plain(amount);

    private static string? AmountOrNull(decimal? amount) => amount is { } value ? Amount(value) : null;
}
