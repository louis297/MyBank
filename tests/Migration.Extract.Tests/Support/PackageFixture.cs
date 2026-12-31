using System.Security.Cryptography;

namespace MyBank.Migration.Extract.Tests.Support;

/// <summary>
/// What the tests of a package share (MG9 R26): a folder of the test's own, an extract and a control report that it writes, and
/// the verb <c>package</c>. After each run it holds that the extract and the report are what they were (R2).
/// </summary>
public abstract class PackageFixture
{
    /// <summary>A folder of the test's own, which exists, under the system's folder for temporary files.</summary>
    protected string Place { get; private set; } = null!;

    /// <summary>The folder of the extract that a test writes.</summary>
    protected string ExtractFolder => Path.Combine(Place, "extract");

    /// <summary>The file of the control report that a test writes.</summary>
    protected string ReportFile => Path.Combine(Place, "report.txt");

    /// <summary>The folder that a package is written into, which does not exist yet.</summary>
    protected string Folder => Path.Combine(Place, "package");

    protected string Output { get; private set; } = string.Empty;

    protected string Error { get; private set; } = string.Empty;

    [SetUp]
    public void MakeAPlace() => Place = Directory.CreateTempSubdirectory("mybank-package-").FullName;

    [TearDown]
    public void RemoveIt() => Directory.Delete(Place, recursive: true);

    /// <summary>Writes an extract and a control report, the small ones unless the test gives others.</summary>
    protected void Write(WrittenExtract? extract = null, WrittenReport? report = null)
    {
        (extract ?? WrittenExtract.Small()).Write(ExtractFolder);
        (report ?? WrittenReport.Small()).Write(ReportFile);
    }

    /// <summary>Runs the verb <c>package</c> with no environment variable set, and gives back its exit code.</summary>
    protected async Task<int> Package(string? folder = null, string batchNumber = "1", string? extract = null, string? report = null)
    {
        var verb = LegacySideVerb.All.SingleOrDefault(verb => verb.Name == "package");
        Assert.That(verb, Is.Not.Null, "the legacy side offers the verb package");
        string[] arguments = [extract ?? ExtractFolder, report ?? ReportFile, batchNumber, folder ?? Folder];
        Assert.That(verb!.WhatIsWrong(arguments), Is.Null);
        var before = Held(arguments[0], arguments[1]);
        var asked = new List<string>();
        await using var output = new StringWriter { NewLine = "\n" };
        await using var error = new StringWriter { NewLine = "\n" };
        var exit = await verb.Run(arguments, name => { asked.Add(name); return null; }, output, error, TimeProvider.System);
        (Output, Error) = (output.ToString(), error.ToString());
        Assert.That(asked, Is.Empty, "the verb reads no environment variable");
        Assert.That(Held(arguments[0], arguments[1]), Is.EqualTo(before), "the extract and the control report are what they were");
        return exit;
    }

    /// <summary>The verb exits with 1, each text is named, nothing is written to standard output, and no folder was made.</summary>
    protected async Task IsRefused(params string[] named)
    {
        Assert.That(await Package(), Is.EqualTo(1));
        foreach (var text in named)
        {
            Assert.That(Error, Does.Contain(text));
        }

        Assert.That(Output, Is.Empty);
        Assert.That(Folder, Does.Not.Exist);
    }

    /// <summary>What is held at some paths: each file with the hash of its bytes.</summary>
    protected static List<string> Held(params string[] paths) =>
    [
        .. paths.SelectMany(path => Directory.Exists(path) ? Directory.EnumerateFileSystemEntries(path) : File.Exists(path) ? [path] : [])
            .Order(StringComparer.Ordinal)
            .Select(entry => $"{entry} {(File.Exists(entry) ? Hash(entry) : "a folder")}"),
    ];

    protected static string Hash(string file) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
}
