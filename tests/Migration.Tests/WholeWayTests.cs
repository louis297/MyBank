using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>
/// MG5 R36: the whole way, from files that this project holds: a small extract of a bank of made-up customers and its control report, in which every cleansing rule but
/// CR11 holds for something. The legacy side writes the package, and the bank's side reads it, so the test also shows that the two agree on what a package is.
/// </summary>
public sealed class WholeWayTests : LoadFixture
{
    private static string Held(string name) => Path.Combine(TestContext.CurrentContext.TestDirectory, "WholeWay", name);

    [Test]
    public async Task An_extract_and_its_control_report_are_packaged_loaded_and_reconciled()
    {
        var core = new CoreToLoad();
        core.Products["SNZD"] = new ProductToOpen("NZD", (0m, 4.38m));
        await Make(core);

        Assert.That(await Run("package", Held("extract"), Held("control-report.txt"), "1", Folder), Is.Zero, Error);
        Assert.That(await Run("load", Folder), Is.Zero, Error);
        Assert.That(OutputLines[4..], Is.EqualTo(new[]
        {
            "batch begun", "customers 3 0", "tax-data 2 0", "accounts 4 0", "gl-balances 5 0", "batch ended", "transit NZD 1090-NZD 0", "transit USD 1090-USD 0",
        }));
        Assert.That(await Reconcile(), Is.Zero, Error);

        var report = await File.ReadAllLinesAsync(Report);
        Assert.That(report, Has.None.Contains("differs").And.None.Contains("fails"));
        Assert.That(report, Has.Member("figure customers 5 -2 3 agrees 0"), "the control report has 5: 1 and 4");
        Assert.That(report, Has.Member("figure balances NZD 708.02 1343.67 2051.69 agrees 0"));
        Assert.That(report[^1], Is.EqualTo("result passes"));
    }
}
