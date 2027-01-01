namespace MyBank.Migration.Tests.Support;

/// <summary>What the tests of <c>mock-run.sh</c> share (MG7 R18): the parts, and the files that an earlier run left.</summary>
public abstract class MockRunFixture() : ScriptFixture("mock-run")
{
    protected static readonly string[] Parts = ["report", "extract", "profile", "package", "reset", "reference-data", "load", "reconcile"];

    /// <summary>Runs the script on the folder of the test, with no word or with one.</summary>
    protected Task<Said> Run(params string[] words) => RunWith([Folder, .. words]);

    /// <summary>Writes files into the folder of the mock run, as an earlier run left them.</summary>
    protected void Holds(params string[] entries)
    {
        Directory.CreateDirectory(Folder);
        foreach (var entry in entries)
        {
            switch (entry)
            {
                case "package":
                    Tools.PackageInto(Folder);
                    break;
                case "extract":
                    Directory.CreateDirectory(Path.Combine(Folder, entry));
                    File.WriteAllText(Path.Combine(Folder, entry, "extract.json"), "{\"form\":1}\n");
                    break;
                default:
                    File.WriteAllText(Path.Combine(Folder, entry), $"{entry} of an earlier run\n");
                    break;
            }
        }
    }
}
