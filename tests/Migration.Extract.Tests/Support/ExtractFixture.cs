using Microsoft.Extensions.Time.Testing;
using MyBank.FineractStandIn;

namespace MyBank.Migration.Extract.Tests.Support;

/// <summary>
/// What the tests of an extract share (MG4, "Test list"): a Fineract stand-in, the four variables, a folder of the test's
/// own and a clock of its own. After each test it holds that the verb sent nothing but GET (R8), and that the password is
/// in neither output and in no file (R6).
/// </summary>
public abstract class ExtractFixture
{
    public const string BaseUrl = "Fineract__BaseUrl";
    public const string Tenant = "Fineract__Tenant";
    public const string User = "Fineract__User";
    public const string Password = "Fineract__Password";

    private const string Secret = "p@ss-9Zq";

    protected StandIn Bank { get; private set; } = null!;

    /// <summary>The variables the verb is handed.</summary>
    protected Dictionary<string, string?> Variables { get; private set; } = null!;

    protected FakeTimeProvider Time { get; private set; } = null!;

    protected StringWriter Output { get; private set; } = null!;

    protected StringWriter Error { get; private set; } = null!;

    /// <summary>A folder of the test's own, which exists, under the system's folder for temporary files.</summary>
    protected string Place { get; private set; } = null!;

    /// <summary>The folder an extract is written into, which does not exist yet.</summary>
    protected string Folder => Path.Combine(Place, "extract");

    protected string[] OutputLines => Output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);

    [SetUp]
    public async Task Prepare()
    {
        Bank = await StandIn.Start(password: Secret);
        Variables = new Dictionary<string, string?>
        {
            [BaseUrl] = Bank.BaseAddress.AbsoluteUri,
            [Tenant] = Bank.Tenant,
            [User] = Bank.User,
            [Password] = Bank.Password,
        };
        Time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 30, 0, 0, 0, TimeSpan.Zero));
        Output = new StringWriter { NewLine = "\n" };
        Error = new StringWriter { NewLine = "\n" };
        Place = Directory.CreateTempSubdirectory("mybank-extract-").FullName;
    }

    [TearDown]
    public async Task LookAtWhatWasSentAndWritten()
    {
        try
        {
            Assert.That(Bank.Requests.Where(request => request.Method != "GET"), Is.Empty, "an extract only reads");
            Assert.That(Output.ToString() + Error, Does.Not.Contain(Secret));
            foreach (var file in Directory.EnumerateFiles(Place, "*", SearchOption.AllDirectories))
            {
                Assert.That(await File.ReadAllTextAsync(file), Does.Not.Contain(Secret), file);
            }
        }
        finally
        {
            Directory.Delete(Place, recursive: true);
            await Bank.DisposeAsync();
            await Output.DisposeAsync();
            await Error.DisposeAsync();
        }
    }

    /// <summary>Runs the verb <c>extract</c> into <see cref="Folder"/>, or into another folder.</summary>
    protected Task<int> Extract(string? folder = null) =>
        LegacySideVerb.All.Single(verb => verb.Name == "extract").Run([folder ?? Folder], Variables.GetValueOrDefault, Output, Error, Time);

    /// <summary>Puts the small bank into the stand-in.</summary>
    private protected SmallBank Fill(long firstId = 1) => SmallBank.Fill(Bank, firstId);

    /// <summary>The extract is made.</summary>
    protected async Task IsMade() => Assert.That(await Extract(), Is.EqualTo(0), Error.ToString());

    /// <summary>The extract is refused, each thing is named, and no file is written.</summary>
    protected async Task IsRefused(params string[] named)
    {
        Assert.That(await Extract(), Is.EqualTo(1));
        foreach (var text in named)
        {
            Assert.That(Error.ToString(), Does.Contain(text));
        }

        Assert.That(Output.ToString(), Is.Empty);
        AssertNoFile();
    }

    /// <summary>The records of a data file, one line each.</summary>
    protected string[] Lines(string file)
    {
        var path = Path.Combine(Folder, file);
        Assert.That(path, Does.Exist);
        var text = File.ReadAllText(path);
        return text.Length == 0 ? [] : text.TrimEnd('\n').Split('\n');
    }

    /// <summary>The body with which the stand-in answers a request that it was sent, asked for once more by the test.</summary>
    protected async Task<string> Raw(StandInRequest request)
    {
        using var http = new HttpClient();
        using var again = new HttpRequestMessage(HttpMethod.Get, Bank.BaseAddress.AbsoluteUri + request.PathAndQuery);
        again.Headers.Add("Fineract-Platform-TenantId", Bank.Tenant);
        again.Headers.Add("Authorization", request.Headers["Authorization"]);
        using var response = await http.SendAsync(again);
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>The folder is not there, or is empty (R27).</summary>
    protected void AssertNoFile() => Assert.That(Directory.Exists(Folder) && Directory.EnumerateFileSystemEntries(Folder).Any(), Is.False, "no file is written");

    /// <summary>Nothing was asked of Fineract, and no folder was made.</summary>
    protected void AssertNothingWasDone()
    {
        Assert.That(Bank.Requests, Is.Empty);
        Assert.That(Directory.Exists(Folder), Is.False);
        Assert.That(Output.ToString(), Is.Empty);
    }
}
