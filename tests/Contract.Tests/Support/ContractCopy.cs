using System.Text.Json;
using System.Text.Json.Nodes;
using SharpYaml.Serialization;
using Microsoft.OpenApi.YamlReader;

namespace MyBank.Contract.Tests;

/// <summary>
/// A copy of the real docs/contracts in a folder of the test's own, laid out as in the repository, for a test that
/// changes one thing and runs the checks on the copy (CH1, Test list).
/// </summary>
public sealed class ContractCopy : IDisposable
{
    public const string Readme = ContractPaths.Readme;
    public static readonly string Description = ContractPaths.Description(1);
    public static readonly string Landed = ContractPaths.Landed(1);
    public static readonly string Changelog = ContractPaths.Changelog(1);
    public static readonly string Examples = ContractPaths.Examples(1);

    private ContractCopy(string root)
    {
        Root = root;
    }

    public string Root { get; }

    public static ContractCopy Make()
    {
        var root = Path.Combine(Path.GetTempPath(), "mybank-contract-tests", Guid.NewGuid().ToString("N"));
        Copy(Path.Combine(RepositoryRoot.Find(), ContractPaths.Folder), Path.Combine(root, ContractPaths.Folder));
        return new ContractCopy(root);
    }

    public IReadOnlyList<ContractFailure> Check() => ContractChecks.Run(Root);

    public string FullPath(string relative) => Path.Combine(Root, relative);

    public string Read(string relative) => File.ReadAllText(FullPath(relative));

    public void Write(string relative, string text)
    {
        var path = FullPath(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public void Delete(string relative)
    {
        var path = FullPath(relative);
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
        else
        {
            File.Delete(path);
        }
    }

    public void CreateFolder(string relative) => Directory.CreateDirectory(FullPath(relative));

    /// <summary>Replaces a text that occurs exactly once in the file.</summary>
    public void Replace(string relative, string old, string replacement)
    {
        var text = Read(relative);
        var first = text.IndexOf(old, StringComparison.Ordinal);
        if (first < 0 || text.IndexOf(old, first + 1, StringComparison.Ordinal) >= 0)
        {
            throw new InvalidOperationException($"'{old}' does not occur exactly once in {relative}.");
        }

        Write(relative, text[..first] + replacement + text[(first + old.Length)..]);
    }

    /// <summary>
    /// The version that the copy's description has, read from its file: a test that changes it, or that needs another,
    /// starts from this one and names none (CH3 R37).
    /// </summary>
    public string DescribedVersion =>
        Tests.Description.Read(Root, Description).Version ?? throw new InvalidOperationException($"{Description} has no version.");

    /// <summary>The minor version after the described one.</summary>
    public string NextVersion
    {
        get
        {
            var numbers = DescribedVersion.Split('.');
            var minor = int.Parse(numbers[1], System.Globalization.CultureInfo.InvariantCulture) + 1;
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{numbers[0]}.{minor}.0");
        }
    }

    /// <summary>Gives the description another version, and nothing else.</summary>
    public void SetDescribedVersion(string version) =>
        Replace(Description, $"\n  version: {DescribedVersion}\n", $"\n  version: {version}\n");

    /// <summary>Gives the changelog's entry of the described version another heading, and nothing else.</summary>
    public void SetNewestHeading(string heading) =>
        Replace(Changelog, $"\n## {DescribedVersion}\n", $"\n## {heading}\n");

    public void Append(string relative, string text) => Write(relative, Read(relative) + text);

    /// <summary>Writes the row of major version 1 in the table of versions, with the cells given as they are written.</summary>
    public void SetVersionRow(string described, string landed)
    {
        var lines = Read(Readme).Split('\n');
        var index = Array.FindIndex(lines, line => line.StartsWith("| 1 | [v1/](v1/) |", StringComparison.Ordinal));
        if (index < 0)
        {
            throw new InvalidOperationException($"No row of major version 1 in {Readme}.");
        }

        lines[index] = $"| 1 | [v1/](v1/) | {described} | {landed} |";
        Write(Readme, string.Join('\n', lines));
    }

    /// <summary>
    /// Changes the description as JSON, and writes it back as JSON, which YAML reads as it is. The test changes the
    /// tree in the same form as the checks read it.
    /// </summary>
    public void EditDescription(Action<JsonObject> edit) => Edit(Description, Description, edit);

    /// <summary>
    /// Lands the description as it is now, under a version, as the last commit of an item does (CH10 R35): the landed
    /// description is a copy of it, and the table of versions names the version. Without a version it is the described one.
    /// </summary>
    public void Land(string? version = null)
    {
        version ??= DescribedVersion;
        Edit(Description, Landed, json => json["info"]!["version"] = version);
        SetVersionRow($"`{DescribedVersion}`", $"`{version}`");
    }

    /// <summary>
    /// Gives the description a new version, with its row and its heading, as an item that changes the contract does: what a test
    /// then changes is no change without a new version (CH10 R37).
    /// </summary>
    public void Raise()
    {
        var (before, next, landed) = (DescribedVersion, NextVersion, VersionTable.Landed(Root, 1));
        SetDescribedVersion(next);
        Replace(Changelog, $"\n## {before}\n", $"\n## {next}\n\nText.\n\n## {before}\n");
        SetVersionRow($"`{next}`", landed == "none" ? "none" : $"`{landed}`");
    }

    private void Edit(string from, string to, Action<JsonObject> edit)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(Read(from)));
        var json = YamlConverter.ToJsonNode(stream.Documents[0])!.AsObject();
        edit(json);
        Write(to, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    /// <summary>Adds the made-up routes, their schemas and their examples.</summary>
    public ContractCopy WithMadeUpRoutes()
    {
        MadeUp.AddTo(this);
        return LandedToo();
    }

    /// <summary>Adds the made-up route whose result is a document, and its example (CH8 R29).</summary>
    public ContractCopy WithMadeUpPaper()
    {
        MadeUpPaper.AddTo(this);
        return LandedToo();
    }

    /// <summary>
    /// Between two items the described version is the landed one, and one version has one description (CH10 R37). What a test
    /// adds to the description has then landed too.
    /// </summary>
    private ContractCopy LandedToo()
    {
        if (VersionTable.Landed(Root, 1) == DescribedVersion)
        {
            Land();
        }

        return this;
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }

        foreach (var folder in Directory.EnumerateDirectories(from))
        {
            Copy(folder, Path.Combine(to, Path.GetFileName(folder)));
        }
    }
}
