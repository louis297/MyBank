using System.Text;

namespace MyBank.Legacy.Tooling;

/// <summary>What Docker gave back: its exit code, its standard output as bytes, and its standard error.</summary>
public sealed record DockerResult(int ExitCode, byte[] Output, string Error)
{
    public static DockerResult Success(string output = "") => new(0, Encoding.UTF8.GetBytes(output), string.Empty);

    public string OutputText => Encoding.UTF8.GetString(Output);

    public bool Succeeded => ExitCode == 0;
}

/// <summary>The <c>docker</c> program could not be started: it is missing from the machine's PATH.</summary>
public sealed class DockerMissingException(Exception? inner = null)
    : ToolingException("Docker is missing: the program docker could not be started. The legacy tooling needs Docker with Compose.", inner);

/// <summary>
/// LG1 R19, R20: the tooling asks something of Docker by starting it as a process. <paramref name="environment"/>
/// is added to the process's environment; a password goes there, never into an argument (R14).
/// </summary>
public interface IDocker
{
    /// <exception cref="DockerMissingException">The program cannot be started.</exception>
    Task<DockerResult> Run(IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, byte[]? input = null);
}
