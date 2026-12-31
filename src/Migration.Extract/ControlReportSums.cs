using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG9 R20: a control report held to its own sums. Each comparison holds for every report that the legacy tooling writes. What is
/// added up here is compared and dropped: no sum of it goes into a package (R24).
/// </summary>
internal static class ControlReportSums
{
    /// <exception cref="ControlReportRefused">Two figures of the report do not agree. The message names the lines that were compared.</exception>
    public static void Hold(ControlReport report)
    {
        Counts(report.Of(ReportKind.Customers), 2, report.Of(ReportKind.CustomerNumbers)[0], 0);
        var accounts = report.Of(ReportKind.Accounts);
        Counts(accounts, 3, report.Of(ReportKind.AccountNumbers)[0], 0);
        foreach (var figure in report.Of(ReportKind.Gl))
        {
            if (figure.Fields[1] != Mapping.GlAccounts.Single(row => row.Code == figure.Fields[0]).Side)
            {
                throw new ControlReportRefused(figure, $"the figure of {figure.Fields[0]} is not on the side of its type");
            }
        }

        foreach (var currency in MappingCurrency.All)
        {
            HoldCurrency(report, currency, [.. accounts.Where(line => line.Fields[1] == currency.Code)]);
        }
    }

    private static void HoldCurrency(ControlReport report, MappingCurrency currency, IReadOnlyList<ReportLine> accounts)
    {
        IReadOnlyList<ReportLine> Of(string kind) => [.. report.Of(kind).Where(line => line.Fields[0] == currency.Code)];
        var (balances, trial) = (Of(ReportKind.Balances)[0], Of(ReportKind.TrialBalance)[0]);
        Counts(accounts, 3, balances, 1);
        Amounts(Of(ReportKind.InterestAsAt), 3, Of(ReportKind.InterestNotPosted)[0], 1);

        var codes = Mapping.GlAccounts.Where(row => row.Currency == currency).Select(row => row.Code).ToHashSet(StringComparer.Ordinal);
        var figures = report.Of(ReportKind.Gl).Where(line => codes.Contains(line.Fields[0])).ToList();
        Amounts([.. figures.Where(line => line.Fields[1] == GlRow.Debit)], 2, trial, 1);
        Amounts([.. figures.Where(line => line.Fields[1] == GlRow.Credit)], 2, trial, 2);

        ReportLine Check(string name) => Of(ReportKind.Check).Single(line => line.Fields[1] == name);
        Verdict(Check(ReportKind.TrialBalanceCheck), trial, 1, trial, 2);
        var (deposits, control) = (Check(ReportKind.DepositsCheck), figures.Single(line => line.Fields[0] == Mapping.DepositsOf(currency.Code)));
        Verdict(deposits, balances, 2, control, 2);
        if (deposits.Differs)
        {
            Same(deposits, 3, balances, 2);
            Same(deposits, 4, control, 2);
        }

        if (Check(ReportKind.MovementsCheck) is { Differs: true } movements)
        {
            Same(movements, 4, balances, 2);
        }
    }

    private static void Counts(IReadOnlyList<ReportLine> lines, int count, ReportLine total, int figure)
    {
        if (lines.Sum(line => (long)line.Count(count)) != total.Count(figure))
        {
            throw new ControlReportRefused([.. lines, total], $"what the other lines count does not add up to the count of the line {total.Kind}");
        }
    }

    private static void Amounts(IReadOnlyList<ReportLine> lines, int amount, ReportLine total, int figure)
    {
        if (lines.Sum(line => line.Amount(amount)) != total.Amount(figure))
        {
            throw new ControlReportRefused([.. lines, total], $"the figures of the other lines do not add up to that of the line {total.Kind}");
        }
    }

    /// <summary>A check agrees exactly when its two figures are equal.</summary>
    private static void Verdict(ReportLine check, ReportLine first, int one, ReportLine second, int other)
    {
        if (first.Amount(one) == second.Amount(other) == check.Differs)
        {
            throw new ControlReportRefused([check, first, second], $"the check {check.Fields[1]} does not say what the figures that it compares say");
        }
    }

    private static void Same(ReportLine check, int compared, ReportLine line, int figure)
    {
        if (check.Amount(compared) != line.Amount(figure))
        {
            throw new ControlReportRefused([check, line], $"the check {check.Fields[1]} compared another figure than that of the line {line.Kind}");
        }
    }
}
