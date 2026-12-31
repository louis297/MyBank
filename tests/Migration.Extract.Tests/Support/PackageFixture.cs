using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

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

    /// <summary>The records of a data file of the package of an extract, which is written.</summary>
    protected async Task<JsonObject[]> RecordsOf(string file, WrittenExtract extract) =>
        [.. (await LinesOf(file, extract)).Select(line => JsonNode.Parse(line)!.AsObject())];

    /// <summary>The lines of a file of the package of an extract, which is written.</summary>
    protected async Task<string[]> LinesOf(string file, WrittenExtract extract)
    {
        Write(extract);
        Assert.That(await Package(), Is.Zero, Error);
        return LinesOf(file);
    }

    /// <summary>The lines of a file of the package that was written: UTF-8 with no byte order mark, each line ended by a line feed.</summary>
    protected string[] LinesOf(string file)
    {
        Assert.That(Path.Combine(Folder, file), Does.Exist);
        var bytes = File.ReadAllBytes(Path.Combine(Folder, file));
        var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        Assert.That(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble), Is.False, "no byte order mark");
        Assert.That(text.Contains('\r'), Is.False);
        Assert.That(text, text.Length == 0 ? Is.Empty : Does.EndWith("\n"));
        return text.Split('\n')[..^1];
    }

    /// <summary>
    /// The extract, with the GL account of its accounts holding what their transactions give, and what the closed ones hold: the
    /// legacy bank's GL holds that also where an account shows another balance (MG6 R25).
    /// </summary>
    protected static WrittenExtract Balanced(WrittenExtract extract)
    {
        foreach (var currency in new[] { "NZD", "USD" })
        {
            var sum = 0m;
            foreach (var account in extract.Records["accounts.jsonl"].Where(account => (string?)account["currency"] == currency))
            {
                sum += (string?)account["status"] == "savingsAccountStatusType.active"
                    ? extract.Records["transactions.jsonl"].Where(transaction => (string?)transaction["account"] == (string?)account["externalId"]).Sum(Moved)
                    : Read((string?)account["accountBalance"]);
            }

            extract.GlAccount($"2010-{currency}")["runningBalance"] = sum.ToString("0.000000", CultureInfo.InvariantCulture);
        }

        return extract;
    }

    private static decimal Moved(JsonObject transaction) =>
        (bool)transaction["reversed"]! || ((string)transaction["transactionType"]!).Split('.')[1] is "onHold" or "release" ? 0
        : Read((string?)transaction["amount"]) * ((string?)transaction["entryType"] switch { "CREDIT" => 1, "DEBIT" => -1, _ => 0 });

    private static decimal Read(string? amount) => amount is null ? 0 : decimal.Parse(amount, CultureInfo.InvariantCulture);

    /// <summary>What a cleansing rule named, as the transform gives it for an extract that it does not stop at (R6).</summary>
    protected async Task<IReadOnlyList<string>> NamedBy(string rule, WrittenExtract extract) => (await Brought(extract)).Rules.Single(done => done.Id == rule).Named;

    /// <summary>What the transform brings of an extract, with no verb run.</summary>
    private protected async Task<Transformed.Brought> Brought(WrittenExtract extract)
    {
        var transformed = Transform.Of(await ExtractReader.Read(extract.Write(ExtractFolder)));
        Assert.That(transformed, Is.InstanceOf<Transformed.Brought>(), string.Join('\n', (transformed as Transformed.Stopped)?.Stops.Select(stop => stop.Line) ?? []));
        return (Transformed.Brought)transformed;
    }

    /// <summary>
    /// The lines <c>stopped</c> of an extract that stops the transform, each after that word: they follow one line with their number,
    /// in ordinal order, and no package is written.
    /// </summary>
    protected async Task<string[]> StopsOf(WrittenExtract extract)
    {
        Write(extract);
        await IsRefused();
        var lines = Error.Split('\n')[..^1];
        var stops = lines[1..];
        Assert.That(lines[0], Does.Match($@"\b{stops.Length}\b"));
        Assert.That(stops, Is.Not.Empty.And.All.StartsWith("stopped "));
        Assert.That(stops, Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
        return [.. stops.Select(line => line["stopped ".Length..])];
    }

    /// <summary>What is held at some paths: each file with the hash of its bytes.</summary>
    protected static List<string> Held(params string[] paths) =>
    [
        .. paths.SelectMany(path => Directory.Exists(path) ? Directory.EnumerateFileSystemEntries(path) : File.Exists(path) ? [path] : [])
            .Order(StringComparer.Ordinal)
            .Select(entry => $"{entry} {(File.Exists(entry) ? Hash(entry) : "a folder")}"),
    ];

    protected static string Hash(string file)
    {
        Assert.That(file, Does.Exist);
        return Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
    }
}
