using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MyBank.Migration.Tests.Support;

/// <summary>
/// What the tests of a script at the root share (MG7 R18; MG8 R31): the script, run by <c>bash</c> with stand-in tools, and a folder for its run outside any working tree.
/// They need no Fineract, no Docker and no database.
/// </summary>
/// <param name="script">The name of the script, without its ending. That of its log is the same.</param>
public abstract class ScriptFixture(string script)
{
    private const int SigInt = 2;

    /// <summary>The password of Fineract's user, as the password store of the legacy tooling gives it. It is made up.</summary>
    protected const string StoredPassword = "TheStoredPasswordOfFineract";

    /// <summary>A folder of the test's own, which exists.</summary>
    protected string Place { get; private set; } = null!;

    protected StandInTools Tools { get; private set; } = null!;

    /// <summary>The folder of the run, which does not exist unless the test makes it.</summary>
    protected string Folder => Path.Combine(Place, "run");

    /// <summary>The variables that the script is given beside PATH. A test adds its own.</summary>
    protected Dictionary<string, string> Variables { get; } = [];

    protected static string Root { get; } = RepositoryRoot.Find();

    [SetUp]
    public void MakeAPlace()
    {
        Place = Directory.CreateTempSubdirectory($"mybank-{script}-").FullName;
        Tools = StandInTools.In(Place);
        var store = Directory.CreateDirectory(Path.Combine(Place, "config", "mybank-legacy")).FullName;
        File.WriteAllText(Path.Combine(store, "passwords.json"), $$"""{"api":"{{StoredPassword}}","database":"another"}""");
        Variables["HOME"] = Place;
        Variables["XDG_CONFIG_HOME"] = Path.Combine(Place, "config");
    }

    [TearDown]
    public void RemoveIt() => Directory.Delete(Place, recursive: true);

    /// <summary>Runs the script with these arguments, from a folder that is not the root of the repository.</summary>
    /// <param name="arguments">All of the arguments.</param>
    /// <param name="interruptAt">The key of a call: the script is sent an interrupt once that call has begun.</param>
    protected async Task<Said> RunWith(IReadOnlyList<string> arguments, string? interruptAt = null)
    {
        var start = new ProcessStartInfo(Tools.Bash)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = Place,
        };
        foreach (var argument in arguments.Prepend(Path.Combine(Root, $"{script}.sh")))
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Clear();
        start.Environment["PATH"] = Tools.SearchPath;
        foreach (var (name, value) in Variables)
        {
            start.Environment[name] = value;
        }

        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var (output, error) = (process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try
        {
            if (interruptAt is not null)
            {
                while (!Tools.Keys.Contains(interruptAt) && !process.HasExited)
                {
                    await Task.Delay(20, limit.Token);
                }

                Assert.That(Kill(process.Id, SigInt), Is.Zero, "the script was there to be interrupted");
            }

            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"The script did not end in time. It had called {string.Join(", ", Tools.Keys)}, and had written:\n{await output}\n{await error}");
        }

        return new Said(process.ExitCode, await output, await error);
    }

    /// <summary>The text of a file in the folder of the run.</summary>
    protected string Written(string name)
    {
        Assert.That(Path.Combine(Folder, name), Does.Exist);
        return File.ReadAllText(Path.Combine(Folder, name));
    }

    /// <summary>Who may do what with a file or a folder. The script runs on no system that has no such thing.</summary>
    protected static UnixFileMode ModeOf(string path) => OperatingSystem.IsWindows() ? UnixFileMode.None : File.GetUnixFileMode(path);

    /// <summary>The lines of the log.</summary>
    protected string[] Log => Written($"{script}.log").Split('\n')[..^1];

    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int Kill(int pid, int signal);
}

/// <summary>What a run of the script gave.</summary>
public sealed record Said(int Exit, string Output, string Error)
{
    public string[] OutputLines => Output.Split('\n')[..^1];

    public string[] ErrorLines => Error.Split('\n')[..^1];
}
