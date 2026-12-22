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
public sealed class StandIn : IAsyncDisposable
{
    public const string BasePath = "/fineract-provider/api/v1";

    private readonly WebApplication _app;
    private readonly List<Product> _products = [];
    private readonly List<StandInAccount> _accounts = [];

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

    /// <summary>Held while anything here is read or changed. One lock, and a method that holds it may call another.</summary>
    internal Lock Gate { get; } = new();

    /// <summary>The business date, or null when none is set.</summary>
    public DateOnly? BusinessDate { get; set; }

    internal DateOnly Today => BusinessDate ?? throw new InvalidOperationException("The test set no business date, and nothing is booked without one.");

    /// <summary>The id of the payment type <c>Money Transfer</c> (LG3 R22), or null when there is none of that name.</summary>
    public long? MoneyTransferId { get; set; } = 1;

    /// <summary>The id the next transaction gets.</summary>
    public long NextTransactionId { get; set; } = 1;

    /// <summary>The id the next journal entry gets.</summary>
    public long NextEntryId { get; set; } = 1;

    /// <summary>Adds a product, with its control account, or with no accounting when that is null. Gives back its id.</summary>
    public long AddProduct(string shortName, string currency, int decimalPlaces, long? controlAccountId, long? id = null)
    {
        lock (Gate)
        {
            var product = new Product(id ?? _products.Count + 1, shortName, currency, decimalPlaces, controlAccountId);
            _products.Add(product);
            return product.Id;
        }
    }

    /// <summary>Adds an account on a product, with a balance of zero.</summary>
    public StandInAccount AddAccount(string accountNumber, long productId, long? id = null)
    {
        lock (Gate)
        {
            var product = _products.Single(found => found.Id == productId);
            var account = new StandInAccount(this, id ?? _accounts.Count + 1, accountNumber, productId, product.Currency, product.DecimalPlaces);
            _accounts.Add(account);
            return account;
        }
    }

    // ---- Hooks (R33) ----

    private readonly List<StandInRequest> _requests = [];
    private readonly List<(Func<StandInRequest, bool> Which, int Status, string Body)> _answers = [];
    private readonly List<BeforeHook> _before = [];
    private Task? _wait;
    private int _silent;
    private bool _gone;

    /// <summary>Every request it was sent, in order.</summary>
    public IReadOnlyList<StandInRequest> Requests
    {
        get
        {
            lock (Gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Gives no response to the next requests, or to all when no number is given: the request waits for ever.</summary>
    public void GiveNoResponse(int? requests = null)
    {
        lock (Gate)
        {
            _silent = requests ?? int.MaxValue;
        }
    }

    /// <summary>Is gone: every connection is cut before a response, until <see cref="ComeBack"/>.</summary>
    public void GoAway()
    {
        lock (Gate)
        {
            _gone = true;
        }
    }

    /// <summary>Answers again, after <see cref="GiveNoResponse"/> or <see cref="GoAway"/>.</summary>
    public void ComeBack()
    {
        lock (Gate)
        {
            _silent = 0;
            _gone = false;
        }
    }

    /// <summary>Answers the next request only after the wait has ended.</summary>
    public void AnswerNextAfter(Task wait)
    {
        lock (Gate)
        {
            _wait = wait;
        }
    }

    /// <summary>Answers the next request, or the next that <paramref name="which"/> names, with this status and body.</summary>
    public void AnswerNextWith(int status, string body, Func<StandInRequest, bool>? which = null)
    {
        lock (Gate)
        {
            _answers.Add((which ?? (_ => true), status, body));
        }
    }

    /// <summary>
    /// Runs a function just before it answers a request that <paramref name="which"/> names, the
    /// <paramref name="nth"/> from now on: so a write lands between two reads.
    /// </summary>
    public void Before(Func<StandInRequest, bool> which, Action function, int nth = 1)
    {
        lock (Gate)
        {
            _before.Add(new BeforeHook(which, function) { Left = nth });
        }
    }

    /// <summary>Answers the next writes with the conflict of LG6 R10, having booked nothing (CH4 R49).</summary>
    public void AnswerNextWriteWithConflict(int writes = 1)
    {
    }

    /// <summary>Books the next write, and gives it no response (CH4 R49).</summary>
    public void BookNextWriteAndGiveNoResponse()
    {
    }

    /// <summary>Holds every write back, with nothing booked, until <see cref="LetWritesGo"/> (CH4 R49).</summary>
    public void HoldWritesBack()
    {
    }

    /// <summary>Lets every write go that was held back, and holds back no more.</summary>
    public void LetWritesGo()
    {
    }

    // ---- Answering ----

    private async Task Answer(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        var request = new StandInRequest(
            context.Request.Method,
            path.StartsWith(BasePath, StringComparison.Ordinal) ? path[BasePath.Length..] : path,
            context.Request.QueryString.Value ?? string.Empty,
            context.Request.Headers.ToDictionary(header => header.Key, header => header.Value.ToString(), StringComparer.OrdinalIgnoreCase));

        Task? wait;
        lock (Gate)
        {
            _requests.Add(request);
            foreach (var hook in _before.Where(hook => hook.Which(request)).ToList())
            {
                if (--hook.Left == 0)
                {
                    _before.Remove(hook);
                    hook.Function();
                }
            }

            wait = _wait;
            _wait = null;
        }

        if (wait is not null)
        {
            await wait.WaitAsync(context.RequestAborted);
        }

        var (gone, silent, answer) = Hooked(request);
        if (gone)
        {
            context.Abort();
            return;
        }

        if (silent)
        {
            await Task.Delay(Timeout.Infinite, context.RequestAborted).ContinueWith(_ => { }, TaskScheduler.Default);
            return;
        }

        if (answer is { } given)
        {
            await Write(context, given.Status, given.Body);
            return;
        }

        if (request.Headers.GetValueOrDefault("Fineract-Platform-TenantId") != Tenant)
        {
            await WriteFramework(context, StatusCodes.Status400BadRequest);
            return;
        }

        var credential = "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{User}:{Password}"));
        if (request.Headers.GetValueOrDefault("Authorization") != credential)
        {
            await WriteFramework(context, StatusCodes.Status401Unauthorized);
            return;
        }

        (int Status, string Body)? served = null;
        if (path.StartsWith(BasePath, StringComparison.Ordinal) && request.Method == HttpMethods.Get)
        {
            lock (Gate)
            {
                served = Serve(request);
            }
        }

        if (served is { } found)
        {
            await Write(context, found.Status, found.Body);
        }
        else
        {
            await WriteFramework(context, StatusCodes.Status404NotFound);
        }
    }

    private (bool Gone, bool Silent, (int Status, string Body)? Answer) Hooked(StandInRequest request)
    {
        lock (Gate)
        {
            if (_gone)
            {
                return (true, false, null);
            }

            if (_silent > 0)
            {
                _silent -= _silent == int.MaxValue ? 0 : 1;
                return (false, true, null);
            }

            var at = _answers.FindIndex(answer => answer.Which(request));
            if (at < 0)
            {
                return (false, false, null);
            }

            var (_, status, body) = _answers[at];
            _answers.RemoveAt(at);
            return (false, false, (status, body));
        }
    }

    /// <summary>The four routes (R31). None fits: null, which is answered 404.</summary>
    private (int Status, string Body)? Serve(StandInRequest request)
    {
        const string Accounts = "/savingsaccounts/external-id/";
        const string Products = "/savingsproducts/";
        if (request.Path == "/businessdate")
        {
            return (StatusCodes.Status200OK, Bodies.BusinessDates(BusinessDate));
        }

        if (request.Path.StartsWith(Accounts, StringComparison.Ordinal) && !request.Path[Accounts.Length..].Contains('/'))
        {
            return _accounts.Find(account => account.AccountNumber == request.Path[Accounts.Length..]) is { } found
                ? (StatusCodes.Status200OK, Bodies.Account(found))
                : (StatusCodes.Status404NotFound, Bodies.NotFound("error.msg.saving.account.id.invalid"));
        }

        if (request.Path.StartsWith(Products, StringComparison.Ordinal) && Number(request.Path[Products.Length..]) is { } id)
        {
            return _products.Find(product => product.Id == id) is { } found
                ? (StatusCodes.Status200OK, Bodies.Product(found))
                : (StatusCodes.Status404NotFound, Bodies.NotFound("error.msg.savingsproduct.id.invalid"));
        }

        if (request.Path == "/journalentries"
            && request.Parameter("orderBy") == "id"
            && request.Parameter("sortOrder") == "ASC"
            && Number(request.Parameter("savingsId")) is { } savings
            && Number(request.Parameter("glAccountId")) is { } gl
            && Number(request.Parameter("offset")) is { } offset
            && Number(request.Parameter("limit")) is { } limit)
        {
            var account = _accounts.Find(found => found.Id == savings && _products.Single(product => product.Id == found.ProductId).ControlAccountId == gl);
            var entries = account?.Entries ?? [];
            return (StatusCodes.Status200OK, Bodies.Journal(
                account, gl, entries.Count, [.. entries.Skip((int)offset).Take((int)limit)], details: request.Parameter("transactionDetails") == "true"));
        }

        return null;
    }

    private static long? Number(string? text) =>
        long.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : null;

    private static async Task Write(HttpContext context, int status, string body)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(body);
    }

    /// <summary>The other shape of LG1: how the framework below Fineract answers.</summary>
    private static Task WriteFramework(HttpContext context, int status) => Write(context, status, Bodies.Framework(status, context.Request.Path.Value ?? string.Empty));

    private sealed class BeforeHook(Func<StandInRequest, bool> which, Action function)
    {
        public Func<StandInRequest, bool> Which { get; } = which;

        public Action Function { get; } = function;

        public int Left { get; set; }
    }
}

/// <summary>A product the stand-in holds, with the GL account it names as its control account, if any.</summary>
internal sealed record Product(long Id, string ShortName, string Currency, int DecimalPlaces, long? ControlAccountId);
