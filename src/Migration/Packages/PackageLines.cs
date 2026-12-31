using MyBank.Migration.Domain;

namespace MyBank.Migration.Packages;

/// <summary>
/// MG5 R5, R6 and R8: a package as its files say it: each file is the one that the control file names, and each line has the form of its kind. Nothing here
/// says that a value is one that the core would take, and no figure was set against another.
/// </summary>
internal sealed record PackageLines
{
    /// <summary>The name of the package: the SHA-256 of its control file (MG9 R17).</summary>
    public required string Name { get; init; }

    public required ControlLine Control { get; init; }

    public required IReadOnlyList<CustomerLine> Customers { get; init; }

    public required IReadOnlyList<AccountLine> Accounts { get; init; }

    public required IReadOnlyList<GlBalanceLine> GlBalances { get; init; }

    public required IReadOnlyList<ProductLine> Products { get; init; }

    public required CleansingReport Cleansing { get; init; }

    /// <summary>Reads a package whole, and writes nothing. Throws <see cref="PackageRefused"/> at the first thing that is not as the form says.</summary>
    /// <param name="folder">The folder of the package.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    public static async Task<PackageLines> Read(string folder, CancellationToken cancellationToken)
    {
        var files = await PackageOnDisk.Read(folder, cancellationToken);
        return new PackageLines
        {
            Name = files.Name,
            Control = files.Control,
            Customers = DataFile.Read(files, PackageFile.Customers, "customerNumber", Customer, customer => customer.CustomerNumber),
            Accounts = DataFile.Read(files, PackageFile.Accounts, "accountNumber", Account, account => account.AccountNumber),
            GlBalances = DataFile.Read(files, PackageFile.GlBalances, "glAccountNumber", GlBalance, balance => balance.GlAccountNumber),
            Products = DataFile.Read(files, PackageFile.Products, "productCode", Product, product => product.ProductCode),
            Cleansing = CleansingLines.Read(TextLines.Of(PackageFile.Cleansing, files.BytesOf(PackageFile.Cleansing))),
        };
    }

    // The members of each record are read in the order of its table, which is the order in which they stand here.
    private static CustomerLine Customer(Place at, Members members) =>
        new(at, members.Text("customerNumber"), members.Text("kind"), members.Text("name"), members.ObjectOrNull("taxData", TaxData));

    private static TaxDataMembers TaxData(Members members) => new(members.Text("taxNumber"), members.AmountOrNull("chosenRate"), members.Flag("exempt"));

    private static AccountLine Account(Place at, Members members) => new(
        at,
        members.Text("accountNumber"),
        members.Text("customerNumber"),
        members.Text("productCode"),
        members.Text("currency"),
        members.Day("firstOpenedOn"),
        members.Day("unusedSince"),
        members.Amount("balance"),
        members.Amount("openingAccruedInterest"),
        members.ObjectOrNull("freeze", freeze => new FreezeMembers(freeze.Text("blocks"), freeze.Text("statedReason"))),
        members.Array("holds", hold => new HoldMembers(hold.Amount("amount"), hold.Text("statedReason"))));

    private static GlBalanceLine GlBalance(Place at, Members members) =>
        new(at, members.Text("glAccountNumber"), members.Text("type"), members.Text("currency"), members.Amount("balance"));

    private static ProductLine Product(Place at, Members members) => new(at, members.Text("productCode"), members.Text("currency"), members.AmountOrNull("rate"));
}

/// <summary>The control file, but for the files that it names, which were held to it (MG9 R17).</summary>
/// <param name="At">Where it stands.</param>
/// <param name="BatchNumber">The batch number.</param>
/// <param name="AsAt"><c>D</c>, at whose close every figure of the package was true.</param>
/// <param name="Extract">The SHA-256 that names the extract.</param>
/// <param name="ControlReport">The SHA-256 of the control report.</param>
/// <param name="Totals">The control totals.</param>
internal sealed record ControlLine(Place At, int BatchNumber, DateOnly AsAt, string Extract, string ControlReport, ControlTotals Totals);

/// <summary>A record of <c>customers.jsonl</c> (MG9 R12).</summary>
internal sealed record CustomerLine(Place At, string CustomerNumber, string Kind, string Name, TaxDataMembers? TaxData);

internal sealed record TaxDataMembers(string TaxNumber, decimal? ChosenRate, bool Exempt);

/// <summary>A record of <c>accounts.jsonl</c> (MG9 R13).</summary>
internal sealed record AccountLine(
    Place At,
    string AccountNumber,
    string CustomerNumber,
    string ProductCode,
    string Currency,
    DateOnly FirstOpenedOn,
    DateOnly UnusedSince,
    decimal Balance,
    decimal OpeningAccruedInterest,
    FreezeMembers? Freeze,
    IReadOnlyList<HoldMembers> Holds);

internal sealed record FreezeMembers(string Blocks, string StatedReason);

internal sealed record HoldMembers(decimal Amount, string StatedReason);

/// <summary>A record of <c>gl-balances.jsonl</c> (MG9 R14).</summary>
internal sealed record GlBalanceLine(Place At, string GlAccountNumber, string Type, string Currency, decimal Balance);

/// <summary>A record of <c>products.jsonl</c> (MG9 R14).</summary>
internal sealed record ProductLine(Place At, string ProductCode, string Currency, decimal? Rate);
