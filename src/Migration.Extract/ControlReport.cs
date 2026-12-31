using System.Globalization;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG9 R18 to R21: a control report as the legacy side reads it: its date and its lines, each by its kind. It exists only when
/// the text was held to form 2 (LG5 R18), to the date of the extract, to its own sums, and to the two checks that no cleansing
/// rule could explain. It is written from the table of LG5 R18, and shares no code with the legacy tooling (ADR 0001 point 48).
/// </summary>
internal sealed class ControlReport
{
    private ControlReport(DateOnly asAt, IReadOnlyList<ReportLine> lines) => (AsAt, Lines) = (asAt, lines);

    public DateOnly AsAt { get; }

    public IReadOnlyList<ReportLine> Lines { get; }

    /// <summary>The lines of a kind, in the order of the report.</summary>
    public IReadOnlyList<ReportLine> Of(string kind) => [.. Lines.Where(line => line.Kind == kind)];

    /// <summary>Reads the text of a control report for an extract that is as at a date.</summary>
    /// <exception cref="ControlReportRefused">The text is no control report of form 2, is as at another date, or does not agree with itself.</exception>
    public static ControlReport Read(byte[] text, DateOnly asAt)
    {
        var lines = ControlReportForm.Read(text);
        var line = lines.Single(line => line.Kind == ReportKind.AsAt);
        if (line.Fields[0] != Member.Written(asAt))
        {
            throw new ControlReportRefused(line, $"it is as at {line.Fields[0]}, and the extract as at {Member.Written(asAt)}");
        }

        var report = new ControlReport(asAt, lines);
        ControlReportSums.Hold(report);
        foreach (var check in report.Of(ReportKind.Check).Where(check => check.Fields[1] is ReportKind.TrialBalanceCheck or ReportKind.RunningBalancesCheck && check.Differs))
        {
            throw new ControlReportRefused(check, $"the check {check.Fields[1]} differs, and no cleansing rule changes a figure of the GL. The legacy bank is looked into first");
        }

        return report;
    }
}

/// <summary>The words that begin a line of a control report (LG5 R18), and the names of its checks (LG5 R16).</summary>
internal static class ReportKind
{
    public const string Form = "control-report";
    public const string AsAt = "as-at";
    public const string Customers = "customers";
    public const string CustomerNumbers = "customer-numbers";
    public const string TaxNumbers = "tax-numbers";
    public const string Accounts = "accounts";
    public const string Blocked = "blocked";
    public const string AccountNumbers = "account-numbers";
    public const string Transactions = "transactions";
    public const string Reversed = "reversed";
    public const string Sum = "sum";
    public const string Balances = "balances";
    public const string OnHold = "on-hold";
    public const string InterestNotPosted = "interest-not-posted";
    public const string InterestAsAt = "interest-as-at";
    public const string Gl = "gl";
    public const string TrialBalance = "trial-balance";
    public const string Check = "check";

    public const string DepositsCheck = "deposits";
    public const string MovementsCheck = "movements";
    public const string RunningBalancesCheck = "running-balances";
    public const string TrialBalanceCheck = "trial-balance";
}

/// <summary>
/// One line of a control report: its number, counted from 1, its kind, and the fields after that word, as they were written. Each
/// field was held to its form, so a count and an amount can be read from it.
/// </summary>
internal sealed record ReportLine(int Number, string Kind, IReadOnlyList<string> Fields)
{
    /// <summary>What a check says when its figures are not equal.</summary>
    public const string DiffersWord = "differs";

    public const string AgreesWord = "agrees";

    /// <summary>Whether the check of this line says that it differs.</summary>
    public bool Differs => Fields[2] == DiffersWord;

    public int Count(int field) => int.Parse(Fields[field], NumberStyles.None, CultureInfo.InvariantCulture);

    public decimal Amount(int field) => ReadAmount.Of(Fields[field])!.Value;
}

/// <summary>MG9 R19 to R21: a control report that is refused. The message names a line by its number, and never holds its text.</summary>
internal sealed class ControlReportRefused(string why) : Exception(why)
{
    public ControlReportRefused(int line, string why)
        : this(FormattableString.Invariant($"The control report, line {line}: {why}."))
    {
    }

    public ControlReportRefused(ReportLine line, string why)
        : this(line.Number, why)
    {
    }

    /// <summary>Figures of several lines that do not agree.</summary>
    public ControlReportRefused(IEnumerable<ReportLine> lines, string why)
        : this($"The control report, lines {string.Join(", ", lines.Select(line => line.Number).Distinct().Order().Select(number => number.ToString(CultureInfo.InvariantCulture)))}: {why}.")
    {
    }
}
