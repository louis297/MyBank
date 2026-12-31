namespace MyBank.Migration.Extract;

/// <summary>
/// MG9 R22 to R24: the control totals of a batch. Each is one figure of the control report, digit for digit, under the bank's word
/// for it. None is worked out here, and none is set against what was extracted.
/// </summary>
internal static class ControlTotals
{
    /// <summary>The state of an account in use, as a control report writes it.</summary>
    private const string Active = "active";

    /// <summary>The member <c>controlTotals</c> of a control file.</summary>
    /// <exception cref="ControlReportRefused">The mapping has no row for something that a line names.</exception>
    public static JsonLine Of(ControlReport report) => new JsonLine()
        .Object("customers", Numbers(report.Of(ReportKind.CustomerNumbers)[0]))
        .Whole("taxNumbersHeld", report.Of(ReportKind.TaxNumbers)[0].Count(0))
        .Object("accounts", Numbers(report.Of(ReportKind.AccountNumbers)[0]))
        .Array("accountsInUse", report.Of(ReportKind.Accounts).Where(line => line.Fields[2] == Active).Select(AccountsInUse))
        .Array("blocks", report.Of(ReportKind.Blocked).Select(Blocks))
        .Array("balances", report.Of(ReportKind.Balances).Select(AccountsAndAmount))
        .Array("onHold", report.Of(ReportKind.OnHold).Select(AccountsAndAmount))
        .Array("interestNotPosted", report.Of(ReportKind.InterestNotPosted).Select(line => new JsonLine().Text("currency", line.Fields[0]).Text("amount", line.Fields[1])))
        .Array("glBalances", report.Of(ReportKind.Gl).Select(GlBalance).OfType<JsonLine>())
        .Array("trialBalance", report.Of(ReportKind.TrialBalance).Select(line => new JsonLine().Text("currency", line.Fields[0]).Text("debits", line.Fields[1]).Text("credits", line.Fields[2])));

    private static JsonLine Numbers(ReportLine line) => new JsonLine().Whole("count", line.Count(0)).Text("sha256", line.Fields[1]);

    private static JsonLine AccountsInUse(ReportLine line)
    {
        var product = Mapping.FindProduct(line.Fields[0]) ?? throw NoRow(line, "the product");
        return new JsonLine().Text("productCode", product.ProductCode).Text("currency", line.Fields[1]).Whole("count", line.Count(3));
    }

    private static JsonLine Blocks(ReportLine line)
    {
        var block = Mapping.FindBlock(LegacyCodes.AccountSubStatusStart + line.Fields[0]) ?? throw NoRow(line, "the sub-status");
        return new JsonLine().Text("blocks", block.Blocks).Whole("count", line.Count(1));
    }

    private static JsonLine AccountsAndAmount(ReportLine line) => new JsonLine().Text("currency", line.Fields[0]).Whole("accounts", line.Count(1)).Text("amount", line.Fields[2]);

    /// <summary>A GL account that becomes none of the new core has no control total, and holds nothing.</summary>
    private static JsonLine? GlBalance(ReportLine line)
    {
        var row = Mapping.GlAccounts.Single(row => row.Code == line.Fields[0]);
        return row.Becomes is { Number: var number } ? new JsonLine().Text("glAccountNumber", number).Text("side", line.Fields[1]).Text("amount", line.Fields[2])
            : line.Amount(2) == 0 ? null
            : throw new ControlReportRefused(line, $"{row.Code} holds a figure, and the mapping gives it no GL account of the new core");
    }

    private static ControlReportRefused NoRow(ReportLine line, string what) => new(line, $"the mapping has no row for {what} that it names");
}
