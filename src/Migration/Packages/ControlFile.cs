using MyBank.Migration.Domain;

namespace MyBank.Migration.Packages;

/// <summary>A file as the control file names it (MG9 R17).</summary>
internal sealed record NamedFile(string Name, int Bytes, string Sha256);

/// <summary>MG9 R17 and R22: the control file: one line, with the members of its table in their order, and the control totals.</summary>
internal static class ControlFile
{
    /// <summary>The form of a package that this build reads (MG5 R35).</summary>
    private const int Form = 2;

    public static (ControlLine Line, IReadOnlyList<NamedFile> Files) Read(IReadOnlyList<TextLine> lines) =>
        lines is [var only]
            ? Members.OfLine(only, members => Read(only.At, members))
            : throw new PackageRefused($"{PackageFile.Control} is not one line.");

    private static (ControlLine Line, IReadOnlyList<NamedFile> Files) Read(Place at, Members members)
    {
        if (members.Count("form") != Form)
        {
            throw members.Refused("form", $"this build reads a package of form {Form} and no other. Make the package anew, from its extract and its control report.");
        }

        var (batchNumber, asAt) = (members.Count("batchNumber"), members.Day("asAt"));
        var (extract, controlReport) = (members.Sha256("extract"), members.Sha256("controlReport"));
        var files = members.Array("files", file => new NamedFile(file.Word("name", [.. PackageFile.Named]), file.Count("bytes"), file.Sha256("sha256")));
        if (!files.Select(file => file.Name).SequenceEqual(PackageFile.Named))
        {
            throw members.Refused("files", $"they are not {string.Join(", ", PackageFile.Named)}, in this order.");
        }

        return (new ControlLine(at, batchNumber, asAt, extract, controlReport, members.Object("controlTotals", Totals)), files);
    }

    // The initializers run in the order in which they stand, which is that of the table of MG9 R22.
    private static ControlTotals Totals(Members totals) => new()
    {
        Customers = totals.Object("customers", Numbers),
        TaxNumbersHeld = totals.Count("taxNumbersHeld"),
        Accounts = totals.Object("accounts", Numbers),
        AccountsInUse = totals.Array(
            "accountsInUse", line => new AccountsInUseTotal(line.Text("productCode"), line.Text("currency"), line.Count("count")), line => $"{line.ProductCode} {line.Currency}"),
        Blocks = totals.Array("blocks", line => new BlocksTotal(line.Word("blocks", "debits", "allActivity", "credits"), line.Count("count")), line => line.Blocks),
        Balances = totals.Array("balances", AccountsAndAmount, line => line.Currency),
        OnHold = totals.Array("onHold", AccountsAndAmount, line => line.Currency),
        InterestNotPosted = totals.Array("interestNotPosted", line => new AmountTotal(line.Text("currency"), line.ReportedAmount("amount")), line => line.Currency),
        GlBalances = totals.Array(
            "glBalances",
            line => new GlBalanceTotal(line.Text("glAccountNumber"), line.Word("side", "debit", "credit"), line.ReportedAmount("amount")),
            line => line.GlAccountNumber),
        TrialBalance = totals.Array(
            "trialBalance", line => new TrialBalanceTotal(line.Text("currency"), line.ReportedAmount("debits"), line.ReportedAmount("credits")), line => line.Currency),
    };

    private static NumbersTotal Numbers(Members members) => new(members.Count("count"), members.Sha256("sha256"));

    private static AccountsAmountTotal AccountsAndAmount(Members members) => new(members.Text("currency"), members.Count("accounts"), members.ReportedAmount("amount"));
}
