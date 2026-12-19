using System.Text;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>One call the stand-in for Docker was asked, with its arguments, environment and input.</summary>
public sealed record DockerCall(IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment, byte[]? Input)
{
    /// <summary>The arguments after <c>compose -f &lt;file&gt;</c>, joined by spaces; empty for another call.</summary>
    public string Compose =>
        Arguments.Count >= 3 && Arguments[0] == "compose" && Arguments[1] == "-f"
            ? string.Join(' ', Arguments.Skip(3))
            : string.Empty;

    public override string ToString() => string.Join(' ', Arguments);
}

/// <summary>
/// The stand-in for Docker (LG1, "Test list"). It records what was asked of it, in order, and gives back what
/// <see cref="Respond"/> chooses: by default success with no output. No test starts the real docker.
/// </summary>
public sealed class FakeDocker : IDocker
{
    private readonly List<DockerCall> _calls = [];

    public Func<DockerCall, DockerResult> Respond { get; set; } = _ => DockerResult.Success();

    /// <summary>When true, the program cannot be started.</summary>
    public bool Missing { get; set; }

    public IReadOnlyList<DockerCall> Calls => _calls;

    public IEnumerable<string> ComposeCalls => _calls.Select(call => call.Compose);

    /// <summary>Forgets the calls recorded so far, after checking what holds of each.</summary>
    public void Forget()
    {
        Forgotten.AddRange(_calls);
        _calls.Clear();
    }

    /// <summary>The calls <see cref="Forget"/> took away.</summary>
    public List<DockerCall> Forgotten { get; } = [];

    public Task<DockerResult> Run(IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, byte[]? input = null)
    {
        if (Missing)
        {
            throw new DockerMissingException();
        }

        var call = new DockerCall([.. arguments], new Dictionary<string, string>(environment), input);
        _calls.Add(call);
        return Task.FromResult(Respond(call));
    }

    public static DockerResult Fails(string error) => new(1, [], error);

    public static DockerResult Gives(byte[] output) => new(0, output, string.Empty);

    public static DockerResult Gives(string output) => new(0, Encoding.UTF8.GetBytes(output), string.Empty);
}
