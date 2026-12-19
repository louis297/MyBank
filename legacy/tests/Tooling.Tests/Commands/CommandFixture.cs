namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// What every test of the command shares: the stand-in for Docker, the canned handler, the test's time, a folder of
/// its own for the password store and <c>legacy/</c>, and the two outputs. After each test it checks what holds in
/// every test of a command: each call to Docker had both values of R11, and no argument and nothing the command
/// wrote held a password.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public abstract class CommandFixture
{
    protected FakeDocker Docker { get; } = new();

    protected CannedHandler Network { get; } = new();

    protected TestTime Time { get; } = new();

    protected StringWriter Output { get; } = new();

    protected StringWriter Error { get; } = new();

    protected TestFolder Folder { get; } = new();

    /// <summary>Passwords that must appear in no argument and nothing the command wrote.</summary>
    protected List<string> Secrets { get; } = [];

    protected string Repository => Path.Combine(Folder.Path, "repository");

    protected string LegacyFolder => Path.Combine(Repository, "legacy");

    protected string StorePath => Path.Combine(Folder.Path, "config", "mybank-legacy", "passwords.json");

    protected PasswordStore Store => new(StorePath, CryptographicRandom.Instance);

    protected string Written => Output.ToString() + Error.ToString();

    protected string[] OutputLines => Output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    [SetUp]
    public void MakeLegacyFolder()
    {
        Directory.CreateDirectory(LegacyFolder);
        File.WriteAllText(Path.Combine(LegacyFolder, "MyBank.Legacy.slnx"), "<Solution />");
        File.WriteAllText(Path.Combine(LegacyFolder, "compose.yaml"), "name: mybank-legacy");
    }

    [TearDown]
    public void CheckEveryCall()
    {
        try
        {
            if (File.Exists(StorePath))
            {
                Secrets.Add(Store.Get(PasswordName.Database));
                Secrets.Add(Store.Get(PasswordName.Api));
            }

            foreach (var call in Docker.Forgotten.Concat(Docker.Calls))
            {
                Assert.That(call.Environment.Keys, Is.SupersetOf(new[] { "MYBANK_LEGACY_DB_PASSWORD", "MYBANK_LEGACY_FINERACT_PORT" }), call.ToString());
                Assert.That(call.Environment["MYBANK_LEGACY_FINERACT_PORT"], Is.EqualTo("14480"));
                foreach (var secret in Secrets)
                {
                    Assert.That(call.Arguments, Has.None.Contains(secret), call.ToString());
                }
            }

            foreach (var secret in Secrets)
            {
                Assert.That(Written, Does.Not.Contain(secret));
            }
        }
        finally
        {
            Folder.Dispose();
        }
    }

    protected Task<int> Run(params string[] arguments) =>
        Command.Run(arguments, new ToolingContext(Docker, Network, Time, new SeededRandom(), LegacyFolder, StorePath, Output, Error));

    /// <summary>Random numbers for passwords made in a test.</summary>
    private sealed class SeededRandom : IRandomSource
    {
        private readonly Random _random = new(19);

        public int Next(int bound) => _random.Next(bound);
    }
}
