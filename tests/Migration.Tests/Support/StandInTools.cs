using System.Text.Json;

namespace MyBank.Migration.Tests.Support;

/// <summary>
/// The stand-in tools of one test (MG7 R18): a folder with files named <c>dotnet</c>, <c>aspire</c> and <c>curl</c>, which write down how they were called, write what
/// the real command would write, and exit as the test says. The files themselves are in <c>StandIns/</c>.
/// </summary>
/// <remarks>
/// The path that the script is given has this folder and a second one, with links to the few programs of the system that the script and the stand-ins use, and nothing
/// else. So no test can reach the real <c>dotnet</c>, <c>aspire</c> or <c>curl</c>, and with them the local bank of whoever runs it. The stand-ins are linked and not
/// copied: a file that was just written cannot always be run while another test starts a process.
/// </remarks>
public sealed class StandInTools
{
    private static readonly string[] OfTheSystem =
        ["bash", "cat", "cp", "date", "dirname", "env", "jq", "mkdir", "realpath", "rm", "sha256sum", "sleep", "tail", "tee"];

    private readonly string _tools;
    private readonly string _system;

    private StandInTools(string place)
    {
        _tools = Directory.CreateDirectory(Path.Combine(place, "tools")).FullName;
        _system = Directory.CreateDirectory(Path.Combine(place, "system")).FullName;
    }

    /// <summary>Makes the folders of a test, or skips it on a machine that cannot run the script.</summary>
    public static StandInTools In(string place)
    {
        var tools = new StandInTools(place);
        foreach (var name in OfTheSystem)
        {
            if (Found(name) is { } program)
            {
                File.CreateSymbolicLink(Path.Combine(tools._system, name), program);
            }
            else
            {
                Assert.Ignore($"The two runs are scripts for bash, and this machine has no {name} on its PATH.");
            }
        }

        foreach (var name in new[] { "stand-in.sh", "dotnet", "aspire", "curl" })
        {
            File.CreateSymbolicLink(Path.Combine(tools._tools, name), Path.Combine(TestContext.CurrentContext.TestDirectory, "StandIns", name));
        }

        foreach (var (name, value) in tools.Secrets)
        {
            Directory.CreateDirectory(Path.Combine(tools._tools, "secrets"));
            File.WriteAllText(Path.Combine(tools._tools, "secrets", name), value);
        }

        Directory.CreateDirectory(Path.Combine(tools._tools, "on"));
        tools.Packages("2026-12-05", MigrationBank);
        return tools;
    }

    /// <summary>The lines of <c>products.jsonl</c> of the migration bank.</summary>
    public static IReadOnlyList<string> MigrationBank { get; } =
    [
        """{"productCode":"CNZD","currency":"NZD","rate":null}""",
        """{"productCode":"CUSD","currency":"USD","rate":null}""",
        """{"productCode":"SNZD","currency":"NZD","rate":"4.38"}""",
        """{"productCode":"SNZD-OLD","currency":"NZD","rate":"3.65"}""",
        """{"productCode":"SUSD","currency":"USD","rate":"1.825"}""",
    ];

    /// <summary>For <see cref="On"/>: a verb that fails before it writes its file or its folder, which is its last argument.</summary>
    public const string WritesNothing = "rm -r \"${arguments[-1]}\"; status=1";

    /// <summary>The secrets of the local run, as the stand-in for <c>aspire</c> gives them. They are made up.</summary>
    public IReadOnlyDictionary<string, string> Secrets { get; } = new[]
    {
        "sqlserver-sa-password", "mybank-owner-password", "mybank-core-password", "mybank-channels-password", "mybank-payments-password", "operator-credential-local",
    }.ToDictionary(name => name, name => $"{name.Replace("-", string.Empty, StringComparison.Ordinal)}{Guid.NewGuid():N}");

    /// <summary>The PATH for the script.</summary>
    public string SearchPath => $"{_tools}:{_system}";

    /// <summary>The program that runs the script.</summary>
    public string Bash => Path.Combine(_system, "bash");

    /// <summary>What was called, in the order of the calls.</summary>
    public IReadOnlyList<Call> Calls => [.. Events().Where(its => its.Event == "begin")];

    /// <summary>The keys of the calls, in their order.</summary>
    public IReadOnlyList<string> Keys => [.. Calls.Select(call => call.Key)];

    /// <summary>The lines that the calls wrote down: one when a call began, and one when it ended.</summary>
    public IReadOnlyList<Call> Events()
    {
        var calls = Path.Combine(_tools, "calls");
        return File.Exists(calls) ? [.. File.ReadLines(calls).Select(line => JsonSerializer.Deserialize<Call>(line, JsonSerializerOptions.Web)!)] : [];
    }

    /// <summary>The one call with a key.</summary>
    public Call The(string key)
    {
        var calls = Calls.Where(call => call.Key == key).ToList();
        Assert.That(calls, Has.Count.EqualTo(1), $"calls of {key}, among {string.Join(", ", Keys)}");
        return calls[0];
    }

    /// <summary>
    /// Adds to what a stand-in does at each call with a key, as text of the shell: <c>status=3</c>, or for a request <c>code=503</c> or <c>answer='…'</c>. The arguments
    /// of the call are in the list <c>arguments</c>.
    /// </summary>
    public void On(string key, string does) => File.WriteAllText(Path.Combine(_tools, "on", key), does);

    /// <summary>Says what the verb <c>package</c> writes.</summary>
    public void Packages(string asAt, IEnumerable<string> products)
    {
        var package = Directory.CreateDirectory(Path.Combine(_tools, "package")).FullName;
        File.WriteAllText(Path.Combine(package, "control.json"), $$"""{"form":2,"batchNumber":1,"asAt":"{{asAt}}"}""" + "\n");
        File.WriteAllLines(Path.Combine(package, "products.jsonl"), products);
    }

    /// <summary>Writes the package that the verb would write into the folder of a run.</summary>
    public void PackageInto(string folder)
    {
        var package = Directory.CreateDirectory(Path.Combine(folder, "package")).FullName;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(_tools, "package")))
        {
            File.Copy(file, Path.Combine(package, Path.GetFileName(file)));
        }
    }

    /// <summary>Takes a tool away, as on a machine that does not have it.</summary>
    public void Without(string tool) => File.Delete(Path.Combine(_tools, tool));

    /// <summary>Takes a program of the system away, or puts another in its place, as text of the shell.</summary>
    public void OfTheSystemIs(string program, string? does = null)
    {
        var file = Path.Combine(_system, program);
        File.Delete(file);
        if (does is not null)
        {
            File.CreateSymbolicLink(file, Path.Combine(TestContext.CurrentContext.TestDirectory, "StandIns", does));
        }
    }

    /// <summary>Takes a secret of the local run away.</summary>
    public void WithoutSecret(string name) => File.Delete(Path.Combine(_tools, "secrets", name));

    private static string? Found(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator).Where(folder => folder.Length > 0).Select(folder => Path.Combine(folder, name)).FirstOrDefault(File.Exists);
}

/// <summary>One call of a stand-in tool.</summary>
/// <param name="Event"><c>begin</c> or <c>end</c>. The line of an end has nothing else.</param>
/// <param name="Tool">Which tool.</param>
/// <param name="Key">What it was called for: the verb of a command, <c>stop-bank-api</c>, <c>alive-bank-worker</c>, or the last part of a path.</param>
/// <param name="Folder">The folder that it was called in.</param>
/// <param name="Arguments">Its arguments.</param>
/// <param name="Variables">The variables of its environment that name a setting of the bank, of the migration tool or of Fineract.</param>
/// <param name="Method">For a request: GET or POST.</param>
/// <param name="Url">For a request: its address.</param>
/// <param name="Credential">For a request: its header <c>Authorization</c>.</param>
/// <param name="Body">For a request: its body.</param>
public sealed record Call(
    string Event, string Tool, string Key, string Folder, string[] Arguments, Dictionary<string, string> Variables, string Method, string Url, string Credential, string Body)
{
    /// <summary>The arguments of the command that <c>dotnet run</c> starts.</summary>
    public IEnumerable<string> AfterTheDashes => Arguments.SkipWhile(argument => argument != "--").Skip(1);
}
