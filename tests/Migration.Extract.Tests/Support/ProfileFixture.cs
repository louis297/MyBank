using System.Security.Cryptography;

namespace MyBank.Migration.Extract.Tests.Support;

/// <summary>
/// What the tests of a data profile share (MG2 R39): a folder of the test's own, an extract that it writes, and the verb
/// <c>profile</c>. After each run it holds that the folder of the extract is what it was (R2).
/// </summary>
public abstract class ProfileFixture
{
    /// <summary>A folder of the test's own, which exists, under the system's folder for temporary files.</summary>
    protected string Place { get; private set; } = null!;

    /// <summary>The folder of the extract that a test writes.</summary>
    protected string Folder => Path.Combine(Place, "extract");

    /// <summary>The file that a data profile is written into, which does not exist yet.</summary>
    protected string ProfileFile => Path.Combine(Place, "profile.txt");

    protected string Output { get; private set; } = string.Empty;

    protected string Error { get; private set; } = string.Empty;

    [SetUp]
    public void MakeAPlace() => Place = Directory.CreateTempSubdirectory("mybank-profile-").FullName;

    [TearDown]
    public void RemoveIt() => Directory.Delete(Place, recursive: true);

    /// <summary>Runs the verb <c>profile</c> with no environment variable set, and gives back its exit code.</summary>
    protected async Task<int> Profile(string? folder = null, string? file = null)
    {
        var verb = LegacySideVerb.All.SingleOrDefault(verb => verb.Name == "profile");
        Assert.That(verb, Is.Not.Null, "the legacy side offers the verb profile");
        var before = Held(folder ?? Folder);
        await using var output = new StringWriter { NewLine = "\n" };
        await using var error = new StringWriter { NewLine = "\n" };
        var exit = await verb!.Run([folder ?? Folder, file ?? ProfileFile], _ => null, output, error, TimeProvider.System);
        (Output, Error) = (output.ToString(), error.ToString());
        Assert.That(Held(folder ?? Folder), Is.EqualTo(before), "nothing is written into the folder of an extract");
        return exit;
    }

    /// <summary>The lines of the data profile of an extract, which is written.</summary>
    protected async Task<string[]> LinesOf(WrittenExtract extract)
    {
        extract.Write(Folder);
        Assert.That(await Profile(), Is.Zero, Error);
        return ProfileLines();
    }

    protected string[] ProfileLines(string? file = null)
    {
        var text = File.ReadAllText(file ?? ProfileFile);
        Assert.That(text, Does.EndWith("\n"));
        return text.Split('\n')[..^1];
    }

    /// <summary>What a finding was found on, as the profile of an extract says it: each line after its word.</summary>
    protected async Task<string[]> FoundIn(WrittenExtract extract, string word) => Found(await LinesOf(extract), word);

    /// <summary>The <c>found</c> lines of a finding, each after its word. They follow its <c>findings</c> line, which gives their number.</summary>
    protected static string[] Found(string[] lines, string word)
    {
        var at = Array.FindIndex(lines, line => line.StartsWith($"findings {word} ", StringComparison.Ordinal));
        Assert.That(at, Is.Not.Negative, $"the finding {word} has a line");
        var found = lines.Skip(at + 1).TakeWhile(line => line.StartsWith("found ", StringComparison.Ordinal)).ToList();
        Assert.That(lines[at], Is.EqualTo($"findings {word} {found.Count}"));
        Assert.That(found, Is.All.StartsWith($"found {word} "));
        Assert.That(found, Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
        return [.. found.Select(line => line[$"found {word} ".Length..])];
    }

    /// <summary>The extract is refused, each text is named, and no data profile is written.</summary>
    protected async Task IsRefused(WrittenExtract extract, params string[] named)
    {
        extract.Write(Folder);
        await IsRefused(named);
    }

    protected async Task IsRefused(params string[] named)
    {
        Assert.That(await Profile(), Is.EqualTo(1));
        foreach (var text in named)
        {
            Assert.That(Error, Does.Contain(text));
        }

        Assert.That(Output, Is.Empty);
        Assert.That(ProfileFile, Does.Not.Exist);
    }

    private static List<string> Held(string folder) =>
        !Directory.Exists(folder) ? [] : [.. Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal).Select(file => $"{Path.GetFileName(file)} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))}")];
}
