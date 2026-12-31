using System.Globalization;

namespace MyBank.Migration.Domain;

/// <summary>What a comparison of the core's own books says (MG5 R33). It is no layer: neither side is outside the core.</summary>
/// <param name="Of"><c>subledger</c> or <c>interest</c>.</param>
/// <param name="Agrees">Whether the core's books agree with themselves.</param>
/// <param name="DifferingAccounts">How many accounts differ.</param>
internal sealed record OwnComparison(string Of, bool Agrees, int DifferingAccounts);

/// <summary>
/// A migration reconciliation (MG5 R25 and R34): the five layers and what the core says of its own books, and the report of it. The report holds no time, no path and
/// no name of a machine or of a user, so the same package and the same core give the same bytes. It holds no name of a customer, no tax number and no stated reason.
/// </summary>
internal sealed record Reconciliation
{
    /// <summary>The form of the report.</summary>
    private const int Form = 1;

    private readonly Package _package;

    private Reconciliation(Package package, IReadOnlyList<Layer> layers, IReadOnlyList<OwnComparison> own) => (_package, Layers, Own) = (package, layers, own);

    /// <summary>In the order of the report.</summary>
    public IReadOnlyList<Layer> Layers { get; }

    /// <summary>What the core says of its own books.</summary>
    public IReadOnlyList<OwnComparison> Own { get; }

    public bool OwnBooksAgree => Own.All(comparison => comparison.Agrees);

    /// <summary>Whether every layer passes and the core's own books agree.</summary>
    public bool Passes => Layers.All(layer => layer.Passes) && OwnBooksAgree;

    /// <summary>Works out every layer, whatever the layers before it found.</summary>
    public static Reconciliation Of(Package package, LoadedCore core, IReadOnlyList<OwnComparison> own)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(core);
        ArgumentNullException.ThrowIfNull(own);
        return new Reconciliation(
            package,
            [CountsLayer.Of(package, core), TotalsLayer.Of(package, core), RecordsLayer.Of(package, core), TrialBalanceLayer.Of(package, core), AccruedInterestLayer.Of(package, core)],
            own);
    }

    /// <summary>The lines of the reconciliation report, in their order.</summary>
    public IReadOnlyList<string> Report() =>
    [
        $"reconciliation {Text(Form)}",
        $"batch {Text(_package.Batch.Value)}",
        $"as-at {_package.AsAt}",
        $"business-date {_package.LoadedOn}",
        $"package {_package.Name}",
        $"extract {_package.Extract}",
        $"control-report {_package.ControlReport}",
        .. Layers.SelectMany(LinesOf),
        .. Own.Select(comparison => $"core {comparison.Of} {Agrees(comparison.Agrees)} {Text(comparison.DifferingAccounts)}"),
        $"result {Passed(Passes)}",
    ];

    /// <summary>The word for whether a layer, or the whole, passes.</summary>
    public static string Passed(bool passes) => passes ? "passes" : "fails";

    private static IEnumerable<string> LinesOf(Layer layer) =>
    [
        $"layer {layer.Name} {layer.FirstSide} core {Passed(layer.Passes)} {Text(layer.Differing)}",
        .. layer.Numbers.Select(numbers => $"numbers {numbers.Of} {numbers.ControlTotal} {numbers.Core} {Agrees(numbers.Agrees)}"),
        .. layer.Compared.Select(compared => $"compared {compared.Of} {Text(compared.InThePackage)} {Text(compared.InTheCore)} {Text(compared.Differing.Count)}"),
        .. layer.Compared.SelectMany(compared => compared.Differing).SelectMany(record => record.Words.Select(word => $"differs {record.Kind} {record.Number} {Text(word)}")),
        .. layer.Figures.SelectMany(LinesOf),
    ];

    private static IEnumerable<string> LinesOf(Figure figure)
    {
        var name = figure.Keys.Length == 0 ? figure.Name : $"{figure.Name} {figure.Keys}";
        return
        [
            $"figure {name} {PlainAmount.Text(figure.First)} {PlainAmount.Text(figure.Change)} {Text(figure.Core)} {Agrees(figure.Agrees)} {Text(figure.Difference)}",
            .. figure.Stated.Select(stated => $"stated {name} {stated.By} {PlainAmount.Text(stated.Amount)}"),
        ];
    }

    private static string Text(DifferingWord word) => word.Figures is { } figures ? $"{word.Word} {PlainAmount.Text(figures.Package)} {Text(figures.Core)}" : word.Word;

    /// <summary>A figure of the core, which may have none.</summary>
    private static string Text(decimal? amount) => amount is { } its ? PlainAmount.Text(its) : "none";

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static string Agrees(bool agrees) => agrees ? "agrees" : "differs";
}
