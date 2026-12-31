using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Migration.Domain;
using MyBank.Migration.Packages;

namespace MyBank.Migration.Tests.Support;

/// <summary>What the tests of the layers share (MG5 R26 to R32): a package as the reader gives it, and a figure as one text. There is no database.</summary>
public abstract class LayerFixture : PackageFixture
{
    /// <summary>The package that a test wrote, the small one unless it gives another.</summary>
    private protected Task<Package> Read(WrittenPackage? package = null)
    {
        var folder = (package ?? SmallPackage.Write()).Write(Folder);
        return new PackageReading(NewZealandAccountNumberRule.OfTheNewCore, new NewZealandTaxRule()).Read(folder, CancellationToken.None);
    }

    /// <summary>The figures of a layer, as texts such as <c>customers | 8 | CR8 -2 | 6 | agrees</c>.</summary>
    private protected static IReadOnlyList<string> TextOf(Layer layer) => [.. layer.Figures.Select(TextOf)];

    /// <summary>One of its figures, by its name and its keys.</summary>
    private protected static string TextOf(Layer layer, string figure) => TextOf(layer.Figures.Single(its => $"{its.Name} {its.Keys}".TrimEnd() == figure));

    /// <summary>The records that a layer lists, as texts such as <c>account 99-0001-0000037-000 balance 1 2, holds</c>.</summary>
    private protected static IReadOnlyList<string> TextOfRecords(Layer layer) =>
        [.. layer.Compared.SelectMany(its => its.Differing).Select(record => $"{record.Kind} {record.Number} {string.Join(", ", record.Words.Select(TextOf))}")];

    private static string TextOf(DifferingWord word) =>
        word.Figures is { } its ? $"{word.Word} {PlainAmount.Text(its.Package)} {(its.Core is { } core ? PlainAmount.Text(core) : "none")}" : word.Word;

    private static string TextOf(Figure figure)
    {
        var stated = figure.Stated.Count == 0 ? "-" : string.Join(", ", figure.Stated.Select(change => $"{change.By} {PlainAmount.Text(change.Amount)}"));
        var core = figure.Core is { } amount ? PlainAmount.Text(amount) : "none";
        var difference = figure.Agrees ? "agrees" : $"differs {(figure.Difference is { } by ? PlainAmount.Text(by) : "none")}";
        return $"{$"{figure.Name} {figure.Keys}".TrimEnd()} | {PlainAmount.Text(figure.First)} | {stated} | {core} | {difference}";
    }
}
