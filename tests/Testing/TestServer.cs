namespace MyBank.Testing;

/// <summary>
/// The SQL Server one test project's run uses (SK2 R23): the server named by <see cref="VariableName"/>, or a
/// container started with Testcontainers when the variable is not set or is empty.
/// </summary>
public sealed class TestServer : IAsyncDisposable
{
    public const string VariableName = "MYBANK_TEST_SQLSERVER";

    /// <summary>How long a run waits for its server to answer.</summary>
    public static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(120);

    private TestServer(string administratorConnectionString, string? containerId)
    {
        AdministratorConnectionString = administratorConnectionString;
        ContainerId = containerId;
    }

    /// <summary>The image that database/sqlserver-image names (SK2 R24).</summary>
    public static string ImageName => throw new NotImplementedException();

    /// <summary>The administrator's connection string, to master.</summary>
    public string AdministratorConnectionString { get; }

    /// <summary>The id of the container this server started, or null when it came from the variable.</summary>
    public string? ContainerId { get; }

    /// <summary>True when a run given this value of the variable starts a container of its own.</summary>
    public static bool StartsContainer(string? variableValue) => throw new NotImplementedException();

    /// <summary>Gets the server for a value of the variable, and waits until it answers, for at most the limit.</summary>
    public static Task<TestServer> StartAsync(string? variableValue, TimeSpan answerLimit) =>
        throw new NotImplementedException();

    /// <summary>Removes the container this server started, if it started one.</summary>
    public ValueTask DisposeAsync() => throw new NotImplementedException();
}
