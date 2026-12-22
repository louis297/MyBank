using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MyBank.FineractStandIn;

/// <summary>
/// The Fineract stand-in (CH9 R31 to R33): a small HTTP server on a port of the loopback interface that it picks. It
/// holds a business date, products, accounts, transactions and journal entries in memory, and serves the four routes
/// the adapter calls below <see cref="BasePath"/>. A test puts things into it here, in process, and not over HTTP.
/// </summary>
public sealed partial class StandIn : IAsyncDisposable
{
    public const string BasePath = "/fineract-provider/api/v1";

    private readonly Lock _gate = new();
    private readonly WebApplication _app;

    private StandIn(string tenant, string user, string password)
    {
        Tenant = tenant;
        User = user;
        Password = password;

        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0));
        // A request that is given no response ends when the stand-in is let go.
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromMilliseconds(200));
        _app = builder.Build();
        _app.Run(Answer);
    }

    public string Tenant { get; }

    public string User { get; }

    public string Password { get; }

    /// <summary>The base address of the stand-in's API.</summary>
    public Uri BaseAddress => new(_app.Urls.Single() + BasePath);

    public static async Task<StandIn> Start(string tenant = "default", string user = "mifos", string password = "StandInPassword1")
    {
        var standIn = new StandIn(tenant, user, password);
        await standIn._app.StartAsync();
        return standIn;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    // ---- What it holds (R32) ----

    /// <summary>The business date, or null when none is set.</summary>
    public DateOnly? BusinessDate { get; set; }

    /// <summary>The id the next transaction gets.</summary>
    public long NextTransactionId { get; set; } = 1;

    /// <summary>The id the next journal entry gets.</summary>
    public long NextEntryId { get; set; } = 1;

    /// <summary>Adds a product, with its control account, or with no accounting when that is null. Gives back its id.</summary>
    public long AddProduct(string shortName, string currency, int decimalPlaces, long? controlAccountId, long? id = null) => 0;

    /// <summary>Adds an account on a product, with a balance of zero.</summary>
    public StandInAccount AddAccount(string accountNumber, long productId, long? id = null) => new(this, 0, accountNumber, productId, string.Empty, 0);

    // ---- Hooks (R33) ----

    /// <summary>Every request it was sent, in order.</summary>
    public IReadOnlyList<StandInRequest> Requests => [];

    /// <summary>Gives no response to the next requests, or to all when no number is given: the request waits for ever.</summary>
    public void GiveNoResponse(int? requests = null)
    {
    }

    /// <summary>Is gone: every connection is cut before a response, until <see cref="ComeBack"/>.</summary>
    public void GoAway()
    {
    }

    /// <summary>Answers again, after <see cref="GiveNoResponse"/> or <see cref="GoAway"/>.</summary>
    public void ComeBack()
    {
    }

    /// <summary>Answers the next request only after the wait has ended.</summary>
    public void AnswerNextAfter(Task wait)
    {
    }

    /// <summary>Answers the next request, or the next that <paramref name="which"/> names, with this status and body.</summary>
    public void AnswerNextWith(int status, string body, Func<StandInRequest, bool>? which = null)
    {
    }

    /// <summary>
    /// Runs a function just before it answers a request that <paramref name="which"/> names, the
    /// <paramref name="nth"/> from now on: so a write lands between two reads.
    /// </summary>
    public void Before(Func<StandInRequest, bool> which, Action function, int nth = 1)
    {
    }

    private Task Answer(HttpContext context) => WriteFramework(context, StatusCodes.Status404NotFound);

    /// <summary>The other shape of LG1: how the framework below Fineract answers.</summary>
    private static async Task WriteFramework(HttpContext context, int status)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            timestamp = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture),
            status,
            error = Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(status),
            path = context.Request.Path.Value,
        });
    }
}
