using System.Text;
using Microsoft.Extensions.Time.Testing;
using MyBank.FineractStandIn;

namespace MyBank.Backends.Fineract.Tests.Support;

/// <summary>
/// What every test of the adapter has: a clock the test controls, a stand-in when it asks for one, or canned
/// responses. When a test ends, each request that was sent is held to CH9 R7 and R11, and each line for the log to CH4.
/// </summary>
[Parallelizable(ParallelScope.All)]
public abstract class AdapterFixture
{
    protected const string Tenant = "default";
    protected const string User = "mifos";
    protected const string Password = "AdapterTestPassword1";
    protected const string Number = "99-0001-0000002-000";

    private readonly List<StandIn> _standIns = [];
    private readonly List<IDisposable> _open = [];

    private protected CannedHandler Handler { get; } = new();

    /// <summary>What the adapter handed the host for its log.</summary>
    protected List<string> Warnings { get; } = [];

    /// <summary>What the adapter handed the host for its log at level Error.</summary>
    protected List<string> Errors { get; } = [];

    protected FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero));

    protected static FineractSettings SettingsOf(Uri address) => new(address, Tenant, User, Password);

    /// <summary>Starts a stand-in with the business date 2026-12-06.</summary>
    protected async Task<StandIn> StartStandIn()
    {
        var standIn = await StandIn.Start(Tenant, User, Password);
        standIn.BusinessDate = new DateOnly(2026, 12, 6);
        _standIns.Add(standIn);
        return standIn;
    }

    /// <summary>
    /// A stand-in with the product CNZD, whose control account is 3, one account in NZD, and the adapter in front of it.
    /// The account is <see cref="Number"/> unless the test gives another.
    /// </summary>
    private protected async Task<Bank> OpenBank(string number = Number)
    {
        var standIn = await StartStandIn();
        var account = standIn.AddAccount(number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3));
        return new Bank(standIn, account, BackendOf(standIn.BaseAddress));
    }

    /// <summary>A client that is answered with the canned responses of <see cref="Handler"/>.</summary>
    private protected FineractClient CannedClient() => Keep(new FineractClient(SettingsOf(new Uri("http://fineract.test/api/v1")), Handler, Time, FineractClient.DefaultLimit));

    /// <summary>A client of an address, over sockets.</summary>
    private protected FineractClient ClientOf(Uri address) => Keep(new FineractClient(SettingsOf(address), FineractClient.Sockets(), Time, FineractClient.DefaultLimit));

    /// <summary>The adapter, answered with the canned responses of <see cref="Handler"/>.</summary>
    protected FineractBackend CannedBackend() => Keep(new FineractBackend(SettingsOf(new Uri("http://fineract.test/api/v1")), Time, Warnings.Add, Errors.Add, Handler, FineractClient.DefaultLimit));

    /// <summary>The adapter of an address, over sockets, as a host makes it.</summary>
    protected FineractBackend BackendOf(Uri address) => Keep(new FineractBackend(SettingsOf(address), Time, Warnings.Add, Errors.Add));

    protected T Keep<T>(T disposable)
        where T : IDisposable
    {
        _open.Add(disposable);
        return disposable;
    }

    /// <summary>Waits until something outside the test's clock has happened, such as a request that arrived.</summary>
    protected static async Task Until(Func<bool> happened)
    {
        for (var n = 0; n < 1000 && !happened(); n++)
        {
            await Task.Delay(10);
        }

        Assert.That(happened(), Is.True, "what the test waits for did not happen in 10 seconds");
    }

    /// <summary>A reason of the port holds no secret, no header, no query and no text of Fineract's (R3, R24).</summary>
    internal static void AssertClean(string reason) => Assert.That(
        reason,
        Does.Not.Contain(Password).And.Not.Contain(Credential).And.Not.Contain("Basic").And.Not.Contain("Authorization").And.Not.Contain("TenantId")
            .And.Not.Contain("?").And.Not.Contain("requested resource").And.Not.Contain("does not exist")
            .And.Not.Contain("duplicate key").And.Not.Contain("Insufficient").And.Not.Contain("Errors contain").And.Not.Contain("unable to handle")
            .And.Not.Contain("Validation errors"));

    private static string Credential => Convert.ToBase64String(Encoding.UTF8.GetBytes($"{User}:{Password}"));

    [TearDown]
    public async Task EveryRequestWasAReadOrABooking()
    {
        var sent = Handler.Sent.Select(request => (request.Method, Url: request.Url, request.Headers))
            .Concat(_standIns.SelectMany(standIn => standIn.Requests).Select(request => (request.Method, Url: request.PathAndQuery, request.Headers)))
            .ToList();
        foreach (var open in _open)
        {
            open.Dispose();
        }

        foreach (var standIn in _standIns)
        {
            await standIn.DisposeAsync();
        }

        foreach (var line in Warnings.Concat(Errors))
        {
            AssertClean(line);
        }

        foreach (var (method, url, headers) in sent)
        {
            // The two writes of a booking (CH4 R38, R41), and no other request that is not a read.
            Assert.That(
                method == "GET" || (method == "POST" && (url.EndsWith("/transactions?command=deposit", StringComparison.Ordinal) || url.EndsWith("/transactions?command=withdrawal", StringComparison.Ordinal))),
                Is.True,
                $"{method} {url}");
            Assert.That(headers.GetValueOrDefault("Fineract-Platform-TenantId"), Is.EqualTo(Tenant));
            Assert.That(headers.GetValueOrDefault("Authorization"), Is.EqualTo("Basic " + Credential));
            Assert.That(headers.GetValueOrDefault("Accept"), Is.EqualTo("application/json"));
            Assert.That(headers.Keys, Has.None.EqualTo("Idempotency-Key").IgnoreCase);
        }
    }
}
