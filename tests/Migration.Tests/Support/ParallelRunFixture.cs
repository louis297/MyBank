namespace MyBank.Migration.Tests.Support;

/// <summary>What the tests of <c>parallel-run.sh</c> share (MG8 R31): the parts, the folder of a mock run that passed, and the files that an earlier run left.</summary>
public abstract class ParallelRunFixture() : ScriptFixture("parallel-run")
{
    protected const string LastDate = "2027-01-04";

    protected static readonly string[] Parts = ["plans", "legacy", "extract", "figures", "forward", "compare"];

    /// <summary>The folder of the mock run that loaded the local bank. Its package is as at 2026-12-05.</summary>
    protected string MockRun => Path.Combine(Place, "mock run");

    [SetUp]
    public void MakeAMockRun()
    {
        Directory.CreateDirectory(MockRun);
        Tools.PackageInto(MockRun);
        File.WriteAllText(Path.Combine(MockRun, "reconciliation.txt"), "reconciliation 1\nlayer counts control-totals core passes 0\nresult passes\n");
    }

    /// <summary>Runs the script from the mock run to the last date, with these words behind it.</summary>
    protected Task<Said> Run(params string[] words) => RunWith([MockRun, Folder, LastDate, .. words]);

    /// <summary>Writes entries into the folder of the parallel run, as an earlier run left them.</summary>
    protected void Holds(params string[] entries)
    {
        Directory.CreateDirectory(Folder);
        foreach (var entry in entries)
        {
            if (entry is "plans" or "extract")
            {
                Directory.CreateDirectory(Path.Combine(Folder, entry));
                File.WriteAllText(Path.Combine(Folder, entry, "a file"), $"{entry} of an earlier run\n");
            }
            else
            {
                File.WriteAllText(Path.Combine(Folder, entry), $"{entry} of an earlier run\n");
            }
        }
    }

    /// <summary>The dates of the run, each as the plans name it.</summary>
    protected static IEnumerable<string> Dates =>
        Enumerable.Range(1, 30).Select(day => new DateOnly(2026, 12, 5).AddDays(day).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
}
