using System.Globalization;
using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>What the tax report of a calendar month says of the core's own books: by how much the tax withheld is above the tax in the GL.</summary>
/// <param name="Currency">The ledger currency.</param>
/// <param name="Month">The first day of the month.</param>
/// <param name="Difference">The difference, or zero.</param>
internal sealed record TaxOfAMonth(Currency Currency, BusinessDate Month, decimal Difference);

/// <summary>
/// MG8 R28: the parallel run report: what each account of the run is in both cores, which rules explain what differs, and what the core says of its own books. It holds
/// no time, no path, no name of a customer and no tax number, so the same package, plans, legacy figures and core give the same bytes.
/// </summary>
internal sealed record ParallelRunReport
{
    private const int Form = 1;

    /// <summary>The rules that hold figures, in the order of their ids, and whether the report names an amount of each.</summary>
    private static readonly IReadOnlyList<(string Rule, bool HasAnAmount)> Rules =
    [
        (ComparedAccount.NoInterest, true), (ComparedAccount.NoTaxData, true), (ComparedAccount.TaxWithheldBefore, true),
        (ComparedAccount.RoundedInterest, true), (ComparedAccount.RoundedTax, true), (ComparedAccount.Dormant, false),
    ];

    private static readonly IReadOnlyList<FigureOfARun> Figures = Enum.GetValues<FigureOfARun>();

    /// <summary>The name of the package.</summary>
    public required string Package { get; init; }

    /// <summary>The SHA-256 of the file of the legacy figures.</summary>
    public required string LegacyFigures { get; init; }

    public required BusinessOfARun Business { get; init; }

    /// <summary>The accounts that did not leave the run, in the order of the account numbers.</summary>
    public required IReadOnlyList<ComparedAccount> Accounts { get; init; }

    /// <summary>What the core's comparisons of its subledger and of its interest say.</summary>
    public required IReadOnlyList<OwnComparison> Own { get; init; }

    /// <summary>What its tax reports say, in the order of the currencies and then of the months.</summary>
    public required IReadOnlyList<TaxOfAMonth> Tax { get; init; }

    /// <summary>Whether no figure of any account is different, and each of the core's own comparisons agrees.</summary>
    public bool Passes => Accounts.All(account => account.Verdict != Verdict.Different) && Own.All(comparison => comparison.Agrees) && Tax.All(month => month.Difference == 0);

    public string Result => $"result {Reconciliation.Passed(Passes)}";

    /// <summary>One line for each figure, with how many accounts are equal, explained and different in it.</summary>
    public IReadOnlyList<string> LinesOfTheFigures =>
        [.. Figures.Select(figure => $"figure {NameOf(figure)} {Held(figure, Verdict.Equal)} {Held(figure, Verdict.Explained)} {Held(figure, Verdict.Different)}")];

    /// <summary>The lines of the report, in their order.</summary>
    public IReadOnlyList<string> Lines =>
    [
        $"parallel-run {Text(Form)}",
        $"package {Package}",
        $"legacy-figures {LegacyFigures}",
        $"dates {Business.Dates.First} {Business.Dates.Last} {Business.Dates.PaymentDate}",
        $"accounts {Text(Accounts.Count + Business.Left.Count)} {Text(Accounts.Count)} {Text(Business.Left.Count)} {Text(Business.NotTakenOn.Count)}",
        $"steps {Text(Business.Steps.Count(step => step.Asked is not AskedOfTheCore.Nothing))} {Text(Business.Steps.Count(step => step.Asked is AskedOfTheCore.Nothing))}",
        .. new[] { Leaving.HistoryWrittenAnew, Leaving.PaidOutAndClosed }.Select(LineOfARuleThatLeavesOut),
        .. Rules.Select(its => LineOfARule(its.Rule, its.HasAnAmount)),
        .. Business.Left.Select(its => $"left-out {its.Rule} {its.Account} {its.Step.BookedOn} {its.Step.Reference}"),
        .. LinesOfTheFigures,
        .. Accounts.SelectMany(account => account.Figures.Where(figure => figure.Verdict == Verdict.Different).Select(figure => LineOfADifference(account, figure))),
        .. Own.Select(comparison => $"core {comparison.Of} {Said(comparison.Agrees, Text(comparison.DifferingAccounts))}"),
        .. Tax.Select(month => $"core tax {month.Currency} {month.Month.ToDateOnly().ToString("yyyy-MM", CultureInfo.InvariantCulture)} {Said(month.Difference == 0, PlainAmount.Text(month.Difference))}"),
        Result,
    ];

    /// <summary>A rule that leaves out explains every account that it covers.</summary>
    private string LineOfARuleThatLeavesOut(string rule)
    {
        var left = Text(Business.Left.Count(its => its.Rule == rule));
        return $"rule {rule} {left} {left} -";
    }

    private string LineOfARule(string rule, bool hasAnAmount)
    {
        var covered = Accounts.SelectMany(account => account.Rules).Where(its => its.Rule == rule).ToList();
        var explained = covered.Where(its => its.Explains).ToList();
        var largest = hasAnAmount ? PlainAmount.Text(explained.Select(its => its.Amount ?? 0).DefaultIfEmpty().Max()) : "-";
        return $"rule {rule} {Text(covered.Count)} {Text(explained.Count)} {largest}";
    }

    private static string LineOfADifference(ComparedAccount account, ComparedFigure figure) =>
        $"different {account.Number} {NameOf(figure.Figure)} {(figure.Date is { } date ? date.ToString() : "-")} {figure.Core} {figure.Legacy} {figure.ExpectedState ?? Text(figure.Expected)} {Text(figure.Allowed)}";

    private string Held(FigureOfARun figure, Verdict verdict) => Text(Accounts.Count(account => account.Of(figure) == verdict));

    private static string NameOf(FigureOfARun figure) => figure switch
    {
        FigureOfARun.State => "state",
        FigureOfARun.OnHold => "on-hold",
        FigureOfARun.Interest => "interest",
        FigureOfARun.Tax => "tax",
        _ => "balance",
    };

    private static string Said(bool agrees, string by) => agrees ? "agrees" : $"differs {by}";

    private static string Text(decimal? amount) => amount is { } its ? PlainAmount.Text(its) : "-";

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
