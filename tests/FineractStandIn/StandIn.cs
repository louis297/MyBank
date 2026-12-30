using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MyBank.FineractStandIn;

/// <summary>
/// The Fineract stand-in (CH9 R31 to R33): a small HTTP server on a port of the loopback interface that it picks. It
/// holds a business date, products, accounts, transactions and journal entries in memory, and serves the routes the
/// adapter calls below <see cref="BasePath"/>: its reads, and the two writes of a booking (CH4 R49). It serves the reads of
/// an extract too (MG4 R30), which are in the other part of this class. A test puts things into it here, in process.
/// </summary>
public sealed partial class StandIn : IAsyncDisposable
{
    public const string BasePath = "/fineract-provider/api/v1";

    private const string Accounts = "/savingsaccounts/external-id/";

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

    /// <summary>Adds an account on a product, with a balance of zero, for a customer when the test names one.</summary>
    public StandInAccount AddAccount(string accountNumber, long productId, long? id = null, StandInCustomer? customer = null)
    {
        lock (Gate)
        {
            var product = _products.Single(found => found.Id == productId);
            var account = new StandInAccount(this, id ?? _accounts.Count + 1, accountNumber, product, customer);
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
    private StandInAccount? _silentFor;
    private int _conflicts;
    private bool _loseNextAnswer;
    private TaskCompletionSource? _held;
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

    /// <summary>
    /// Gives no response to a request that names this account, by its number or its id, until <see cref="ComeBack"/>: the request waits
    /// for ever. Every other request is answered (CH11 R19).
    /// </summary>
    public void GiveNoResponseFor(StandInAccount account)
    {
        lock (Gate)
        {
            _silentFor = account;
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

    /// <summary>Answers again, after <see cref="GiveNoResponse"/>, <see cref="GiveNoResponseFor"/> or <see cref="GoAway"/>.</summary>
    public void ComeBack()
    {
        lock (Gate)
        {
            _silent = 0;
            _silentFor = null;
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
        lock (Gate)
        {
            _conflicts = writes;
        }
    }

    /// <summary>Books the next write, and gives it no response (CH4 R49).</summary>
    public void BookNextWriteAndGiveNoResponse()
    {
        lock (Gate)
        {
            _loseNextAnswer = true;
        }
    }

    /// <summary>Holds every write back, with nothing booked, until <see cref="LetWritesGo"/> (CH4 R49).</summary>
    public void HoldWritesBack()
    {
        lock (Gate)
        {
            _held ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    /// <summary>Lets every write go that was held back, and holds back no more.</summary>
    public void LetWritesGo()
    {
        lock (Gate)
        {
            _held?.SetResult();
            _held = null;
        }
    }

    /// <summary>The most requests that were under way at once.</summary>
    public int MostAtOnce { get; private set; }

    private int _underWay;

    // ---- Answering ----

    private async Task Answer(HttpContext context)
    {
        lock (Gate)
        {
            MostAtOnce = Math.Max(MostAtOnce, ++_underWay);
        }

        try
        {
            await AnswerOne(context);
        }
        finally
        {
            lock (Gate)
            {
                _underWay--;
            }
        }
    }

    private async Task AnswerOne(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        using var reader = new StreamReader(context.Request.Body);
        var sent = await reader.ReadToEndAsync(context.RequestAborted);
        var request = new StandInRequest(
            context.Request.Method,
            path.StartsWith(BasePath, StringComparison.Ordinal) ? path[BasePath.Length..] : path,
            context.Request.QueryString.Value ?? string.Empty,
            context.Request.Headers.ToDictionary(header => header.Key, header => header.Value.ToString(), StringComparer.OrdinalIgnoreCase),
            sent);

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

        if (path.StartsWith(BasePath, StringComparison.Ordinal) && Write(request) is { } write)
        {
            await AnswerWrite(context, write);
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

    /// <summary>The account number and the kind of a booking, or null when the request is not one of the two writes.</summary>
    private static (string Number, bool Deposit, string Body)? Write(StandInRequest request)
    {
        const string End = "/transactions";
        return request.Method == HttpMethods.Post
            && request.Path.StartsWith(Accounts, StringComparison.Ordinal)
            && request.Path.EndsWith(End, StringComparison.Ordinal)
            && request.Parameter("command") is "deposit" or "withdrawal"
                ? (request.Path[Accounts.Length..^End.Length], request.Parameter("command") == "deposit", request.Body)
                : null;
    }

    private async Task AnswerWrite(HttpContext context, (string Number, bool Deposit, string Body) write)
    {
        Task? held;
        lock (Gate)
        {
            held = _held?.Task;
        }

        if (held is not null)
        {
            await held.WaitAsync(context.RequestAborted);
        }

        (int Status, string Body) answer;
        bool lost;
        lock (Gate)
        {
            if (_conflicts > 0)
            {
                _conflicts--;
                (answer, lost) = ((StatusCodes.Status409Conflict, Bodies.Conflict()), false);
            }
            else
            {
                answer = Book(write.Number, write.Deposit, write.Body);
                lost = _loseNextAnswer;
                _loseNextAnswer = false;
            }
        }

        if (lost)
        {
            await Task.Delay(Timeout.Infinite, context.RequestAborted).ContinueWith(_ => { }, TaskScheduler.Default);
            return;
        }

        await Write(context, answer.Status, answer.Body);
    }

    /// <summary>
    /// A deposit or a withdrawal, as Fineract books or refuses one (LG6 R9, R11, R14, R24, R40, R44, and R70 to R72). No rule
    /// of LG6 says which refusal comes first when two hold; here the account is looked at before the money, and the money
    /// before the external id.
    /// </summary>
    private (int Status, string Body) Book(string number, bool deposit, string json)
    {
        const string Transaction = "validation.msg.savingsaccount.transaction.";
        if (_accounts.Find(found => found.AccountNumber == number) is not { } account)
        {
            return (StatusCodes.Status404NotFound, Bodies.NotFound("error.msg.saving.account.id.invalid"));
        }

        using var document = System.Text.Json.JsonDocument.Parse(json);
        var body = document.RootElement;
        if (!body.TryGetProperty("paymentTypeId", out _))
        {
            return Bodies.Invalid(Transaction + "paymentTypeId.cannot.be.blank");
        }

        var amount = decimal.Round(body.GetProperty("transactionAmount").GetDecimal(), account.DecimalPlaces, MidpointRounding.ToEven);
        if (body.GetProperty("transactionAmount").GetDecimal() <= 0m)
        {
            return Bodies.Invalid(Transaction + "transactionAmount.not.greater.than.zero");
        }

        var date = DateOnly.ParseExact(body.GetProperty("transactionDate").GetString()!, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (date > Today)
        {
            return Bodies.Invalid("error.msg.savingsaccount.transaction.in.the.future");
        }

        if (account.Closed)
        {
            return Bodies.Invalid("error.msg.savingsaccount.transaction.account.is.not.active");
        }

        if (account.Blocked == AccountBlock.Both || account.Blocked == (deposit ? AccountBlock.Credits : AccountBlock.Debits))
        {
            return Bodies.Blocked(account.Blocked);
        }

        if (!deposit && amount > account.AvailableBalance)
        {
            return Bodies.LackOfMoney();
        }

        var externalId = body.TryGetProperty("externalId", out var given) ? given.GetString() : null;
        if (externalId is not null && _accounts.Any(any => any.Transactions.Any(tx => tx.ExternalId == externalId)))
        {
            // The refused request has used up an id of the series (LG6 R27).
            NextTransactionId++;
            return Bodies.ExternalIdInUse(externalId);
        }

        var id = deposit ? account.Deposit(amount, date, externalId: externalId) : account.Withdraw(amount, date, externalId: externalId);
        return (StatusCodes.Status200OK, Bodies.Booked(account, id, body.GetProperty("paymentTypeId").GetInt64()));
    }

    private (bool Gone, bool Silent, (int Status, string Body)? Answer) Hooked(StandInRequest request)
    {
        lock (Gate)
        {
            if (_gone)
            {
                return (true, false, null);
            }

            if (_silentFor is { } account && Names(request, account))
            {
                return (false, true, null);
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

    /// <summary>Whether a request names the account: in its path by the number or the id, or as the account of a journal.</summary>
    private static bool Names(StandInRequest request, StandInAccount account) =>
        $"{request.Path}/".StartsWith($"{Accounts}{account.AccountNumber}/", StringComparison.Ordinal)
        || $"{request.Path}/".StartsWith($"/savingsaccounts/{account.Id}/", StringComparison.Ordinal)
        || (request.Path == "/journalentries" && Number(request.Parameter("savingsId")) == account.Id);

    /// <summary>The routes that read (R31; CH4 R49). None fits: null, which is answered 404.</summary>
    private (int Status, string Body)? Serve(StandInRequest request)
    {
        const string Products = "/savingsproducts/";
        if (request.Path == "/businessdate")
        {
            return (StatusCodes.Status200OK, Bodies.BusinessDates(BusinessDate));
        }

        if (request.Path == "/paymenttypes")
        {
            return (StatusCodes.Status200OK, Bodies.PaymentTypes(MoneyTransferId));
        }

        if (Transaction(request.Path) is { } transaction)
        {
            return transaction;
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
                ? (StatusCodes.Status200OK, Bodies.Product(found, _glAccounts))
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

        return ServeForAnExtract(request);
    }

    /// <summary>A transaction read by its external id through its account, or by its id, or null for another path (LG6 R25, R69).</summary>
    private (int Status, string Body)? Transaction(string path)
    {
        const string ById = "/savingsaccounts/";
        const string Middle = "/transactions/";
        const string ByExternalId = Middle + "external-id/";
        (int, string) Found(StandInAccount account, StandInTransaction transaction) =>
            (StatusCodes.Status200OK, Bodies.Transaction(account, transaction));

        if (path.StartsWith(Accounts, StringComparison.Ordinal) && path.IndexOf(ByExternalId, StringComparison.Ordinal) is > 0 and var at)
        {
            var externalId = path[(at + ByExternalId.Length)..];
            if (_accounts.Find(found => found.AccountNumber == path[Accounts.Length..at]) is not { } account)
            {
                return (StatusCodes.Status404NotFound, Bodies.NotFound("error.msg.saving.account.id.invalid"));
            }

            bool IsIt(StandInTransaction transaction) => transaction.ExternalId == externalId && !transaction.HeldBack;
            return account.Transactions.FirstOrDefault(IsIt) is { } transaction ? Found(account, transaction)
                : (StatusCodes.Status404NotFound, Bodies.NotFound(
                    _accounts.Any(any => any.Transactions.Any(IsIt))
                        ? "error.msg.saving.account.trasaction.id.invalid"
                        : "error.msg.saving.account.trasaction.external.id.invalid"));
        }

        if (path.StartsWith(ById, StringComparison.Ordinal)
            && path.IndexOf(Middle, StringComparison.Ordinal) is > 0 and var middle
            && Number(path[ById.Length..middle]) is { } savings
            && Number(path[(middle + Middle.Length)..]) is { } id)
        {
            var account = _accounts.Find(found => found.Id == savings);
            return account?.Transactions.FirstOrDefault(tx => tx.Id == id && !tx.HeldBack) is { } transaction
                ? Found(account, transaction)
                : (StatusCodes.Status404NotFound, Bodies.NotFound("error.msg.saving.account.trasaction.id.invalid"));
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
internal sealed record Product(long Id, string ShortName, string Currency, int DecimalPlaces, long? ControlAccountId)
{
    public string Name { get; init; } = ShortName;

    public decimal Rate { get; init; }

    /// <summary>Every GL account that the product names, when the test gave it its accounting; null for a product with the control account alone.</summary>
    public ProductAccounting? Accounting { get; init; }

    public StandInTaxGroup? TaxGroup { get; init; }

    /// <summary>The GL account of the other journal entry of a transaction (LG2 R9; LG6 R41), or null when the product has no accounting.</summary>
    public long? OtherSideOf(TransactionKind kind) => Accounting is null ? null
        : kind == TransactionKind.InterestPosting ? Accounting.InterestExpense
        : kind == TransactionKind.WithholdTax ? TaxGroup?.Components[0].CreditAccount
        : Accounting.Settlement;
}
