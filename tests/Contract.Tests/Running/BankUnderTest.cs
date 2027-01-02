using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Contract.Tests;

/// <summary>A credential as the bank gave it once: its id, and its secret.</summary>
public sealed record IssuedCredential(string CredentialId, string Secret);

/// <summary>
/// The bank under test (CH3 R29): bank-api and bank-worker, each a process of its own, on a database that no other bank
/// under test uses, with the test backend as their backend. It is set up through operator routes and seen through HTTP
/// (R31): nothing here reads or writes the database. Its credentials are issued there too (CH7 R37). It can go on with a
/// second test backend, on the same database (CO2 R30).
/// </summary>
public sealed class BankUnderTest : IAsyncDisposable
{
    /// <summary>The corporate customer that the tests pull as.</summary>
    public const string First = "first";

    /// <summary>Another corporate customer.</summary>
    public const string Second = "second";

    /// <summary>The operationId of the feed route.</summary>
    public const string ListEntries = "listEntries";

    /// <summary>The operationId of the payment route.</summary>
    public const string SendPaymentInstruction = "sendPaymentInstruction";

    /// <summary>The operationId of the return route.</summary>
    public const string SendReturnInstruction = "sendReturnInstruction";

    /// <summary>The operationId of the statement route.</summary>
    public const string GetStatement = "getStatement";

    /// <summary>The account of every payer.</summary>
    public const string PayerAccount = "12-3456-0123456-000";

    private const string EverySecond = "00:00:01";

    /// <summary>The reasons of a refusal in the words of the port (CH10 R5), but for the one that is an error kind of the contract too.</summary>
    private static readonly string[] PortReasons = ["insufficientFunds", "accountClosed", "accountBlocked", "currencyDiffers"];

    private static readonly ConcurrentDictionary<string, Lazy<Task<BankUnderTest>>> SharedBanks = new();
    private static readonly ResponseCheck Check = ResponseCheck.Real();

    private readonly TestDatabase _database;
    private readonly ConcurrentDictionary<string, string> _secrets = new();
    private readonly ConcurrentQueue<string> _everySecret = new();
    private readonly string _operatorSecret = Secret();
    private readonly ConcurrentDictionary<string, bool> _inwardPaymentIds = new();

    /// <summary>The test backends that the bank was on before. They live until the bank ends: a test may still ask one what it holds.</summary>
    private readonly List<ITestBackend> _left = [];
    private HttpClient? _operator;
    private HostProcess? _api;
    private HostProcess? _worker;

    private BankUnderTest(TestDatabase database, ITestBackend backend)
    {
        _database = database;
        Backend = backend;
    }

    /// <summary>The test backend that the hosts are on: after a change of backend, the second.</summary>
    public ITestBackend Backend { get; private set; }

    public HostProcess Api => _api ?? throw new InvalidOperationException("bank-api is stopped.");

    public HostProcess Worker => _worker ?? throw new InvalidOperationException("bank-worker is stopped.");

    /// <summary>The entry ids, the payment ids and the statement ids that the reference consumers of this bank hold.</summary>
    public RunIds Ids { get; } = new();

    /// <summary>
    /// The one bank under test of a backend that the tests share. Each test uses accounts of its own, and none stops a
    /// host or takes the backend away.
    /// </summary>
    public static Task<BankUnderTest> Shared(string backend) =>
        SharedBanks.GetOrAdd(backend, name => new Lazy<Task<BankUnderTest>>(() => Start(name))).Value;

    /// <summary>Ends every shared bank. The run calls it after its last test.</summary>
    public static async Task EndShared()
    {
        foreach (var bank in SharedBanks.Values)
        {
            await (await bank.Value).DisposeAsync();
        }
    }

    /// <summary>A bank under test of the caller's own, with the corporate customers <see cref="First"/> and <see cref="Second"/>.</summary>
    public static async Task<BankUnderTest> Start(string backend)
    {
        var database = await TestRun.FreshDatabase();
        var bank = new BankUnderTest(database, await Backends.Start(backend, database));
        try
        {
            await bank.StartHosts();
            foreach (var customer in new[] { First, Second })
            {
                await bank.Make(customer);
            }

            return bank;
        }
        catch
        {
            await bank.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Goes on with a second test backend on the same database (CO2 R30): stops both hosts, and starts both with that one's settings. It is made with the business date
    /// of the first, and takes the accounts on. Gives back the accounts there, in their order. The feeds stay where they are until an operator carries them over.
    /// </summary>
    public async Task<IReadOnlyList<ITestAccount>> GoOnWith(string backend, IReadOnlyList<AccountThatGoesOn> accounts)
    {
        var date = await Backend.BusinessDate();
        await Task.WhenAll(StopApi(), StopWorker());
        var (next, there) = Backends.GoOn(backend, _database, date, accounts);
        _left.Add(Backend);
        Backend = next;
        await StartHosts();
        return there;
    }

    /// <summary>Asks what stands in the way of a carry-over, as an operator does (CO2 R13).</summary>
    public Task<JsonElement> CheckCarryOver(string from, string to) => ReadOperator($"channels/carry-overs/{from}/{to}");

    /// <summary>Asks for a carry-over, as an operator does (CO2 R11).</summary>
    public Task<JsonElement> CarryOver(string from, string to) => AskOperator("channels/carry-overs", new { from, to });

    /// <summary>The feeds of the bank, as an operator reads them, by their account numbers.</summary>
    public async Task<IReadOnlyDictionary<string, JsonElement>> ReadFeeds() =>
        (await ReadOperator("channels/feeds")).GetProperty("feeds").EnumerateArray().ToDictionary(feed => feed.GetProperty("accountNumber").GetString()!);

    /// <summary>The waiting work of the payments module, as an operator reads it: how many instructions, recalls and clearing bookings.</summary>
    public async Task<(int Instructions, int Recalls, int ClearingBookings)> ReadWaitingWork()
    {
        var work = await ReadOperator("payments/waiting-work");
        return (work.GetProperty("instructions").GetInt32(), work.GetProperty("recalls").GetInt32(), work.GetProperty("clearingBookings").GetInt32());
    }

    /// <summary>Starts both hosts, and waits until each is alive.</summary>
    public Task StartHosts() => Task.WhenAll(StartApi(), StartWorker());

    /// <summary>Starts bank-api, at new ports, and waits until it is alive.</summary>
    public async Task StartApi()
    {
        var operatorAddress = $"http://127.0.0.1:{HostProcess.FreeLoopbackPort()}";
        var variables = Variables();
        variables["Operator__Url"] = operatorAddress;
        variables["Operator__Credentials__contract-tests"] = _operatorSecret;
        _operator?.Dispose();
        _operator = new HttpClient { BaseAddress = new Uri(operatorAddress), Timeout = HostProcess.RequestLimit };
        _operator.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _operatorSecret);
        _api = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);
        await IsAlive("bank-api", _api);
        await Backend.BankApiIsAlive(_operator);
    }

    /// <summary>Starts bank-worker, at a new port, and waits until it is alive.</summary>
    public async Task StartWorker()
    {
        var variables = Variables();
        variables["Channels__Intake__Interval"] = EverySecond;

        // CH10 R47: the tests move the business date on many times in one run, and two ticks may be several days apart.
        variables["Channels__Intake__BusinessDateJumpLimit"] = "366";
        variables["Payments__Completion__Interval"] = EverySecond;
        variables["Payments__Clearing__Interval"] = EverySecond;
        _worker = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
        await IsAlive("bank-worker", _worker);
    }

    /// <summary>Stops bank-worker, as a container runtime does.</summary>
    public async Task StopWorker()
    {
        await Stop(Worker);
        _worker = null;
    }

    /// <summary>Stops bank-api, as a container runtime does.</summary>
    public async Task StopApi()
    {
        await Stop(Api);
        _api = null;
    }

    /// <summary>A corporate customer of the test's own, and the credential that was issued to it.</summary>
    public async Task<(string Id, IssuedCredential Credential)> NewCorporateCustomer()
    {
        var customer = $"c-{Guid.NewGuid().ToString("N")[..16]}";
        return (customer, await Make(customer));
    }

    /// <summary>Issues a credential to a corporate customer, through the operator route.</summary>
    public async Task<IssuedCredential> Issue(string customer)
    {
        var body = await AskToIssue(customer);
        Assert.That(body.GetProperty("outcome").GetString(), Is.EqualTo("issued"));
        var issued = new IssuedCredential(body.GetProperty("credentialId").GetString()!, body.GetProperty("secret").GetString()!);
        _everySecret.Enqueue(issued.Secret);
        return issued;
    }

    /// <summary>Asks for a credential, and gives back what the operator route answered.</summary>
    public Task<JsonElement> AskToIssue(string customer) =>
        AskOperator($"channels/corporate-customers/{customer}/credentials", new { requestId = Guid.NewGuid().ToString("N") });

    /// <summary>Withdraws a credential, through the operator route.</summary>
    public Task Withdraw(IssuedCredential credential) => Operate("withdrawn-credentials", new { credentialId = credential.CredentialId }, "withdrawn");

    /// <summary>Starts a feed for an account, through the operator route.</summary>
    public Task StartFeed(ITestAccount account) => StartFeed(account.Number, account.Currency);

    /// <summary>The same, in any currency, and also for an account that the backend does not have (CH10 R47).</summary>
    public Task StartFeed(string account, string currency) => Operate("feeds", new { accountNumber = account, currency }, "started");

    /// <summary>Gives an account that has a feed to a corporate customer, through the operator route.</summary>
    public Task Give(ITestAccount account, string customer) => Give(account.Number, customer);

    public Task Give(string account, string customer) => Operate($"corporate-customers/{customer}/accounts", new { accountNumber = account }, "given");

    /// <summary>Withdraws the feed of an account, through the operator route (CH10 R25).</summary>
    public Task WithdrawFeed(string account) => Operate(
        "withdrawn-feeds", new { requestId = Guid.NewGuid().ToString("N"), accountNumber = account, reason = "Started wrongly" }, "withdrawn");

    /// <summary>Ends a corporate customer's use of an account, through the operator route (CH10 R28).</summary>
    public Task EndUse(string account, string customer) => Operate(
        $"corporate-customers/{customer}/withdrawn-accounts", new { requestId = Guid.NewGuid().ToString("N"), accountNumber = account, reason = "No longer theirs" }, "withdrawn");

    /// <summary>
    /// Injects an inward payment for an account, as an operator does (CH5 R35), and gives back its inward payment id. The
    /// request id is a new one when none is given.
    /// </summary>
    public async Task<string> Inject(ITestAccount account, string amount = "250.00", string payer = "Aroha Ngāta", string? requestId = null, string? reference = "INV 20417")
    {
        var injection = new JsonObject
        {
            ["requestId"] = requestId ?? Guid.NewGuid().ToString("N"),
            ["accountNumber"] = account.Number,
            ["amount"] = new JsonObject { ["amount"] = amount, ["currency"] = account.Currency },
            ["payer"] = new JsonObject { ["name"] = payer, ["account"] = PayerAccount },
        };
        if (reference is not null)
        {
            injection["reference"] = reference;
        }

        var body = await AskOperator("payments/inward-payments", injection);
        Assert.That(body.GetProperty("outcome").GetString(), Is.EqualTo("recorded"));
        var id = body.GetProperty("inwardPaymentId").GetString()!;
        _inwardPaymentIds.TryAdd(id, true);
        return id;
    }

    /// <summary>Says that an outward payment comes back, and gives back the outcome, with the state when there is one.</summary>
    public async Task<string> ComesBack(string paymentId, string reason = "AC04")
    {
        var body = await AskOperator("payments/returned-outward-payments", new { requestId = Guid.NewGuid().ToString("N"), paymentId, returnReason = reason });
        return OutcomeOf(body);
    }

    /// <summary>
    /// Recalls an inward payment, as an operator does (CH6 R37), and gives back the outcome, with the state when there is one, or
    /// the kind of the error. The request id is a new one when none is given.
    /// </summary>
    public async Task<string> Recall(string inwardPaymentId, string? requestId = null)
    {
        using var response = await _operator!.PostAsJsonAsync("/operator/payments/recalls", new { requestId = requestId ?? Guid.NewGuid().ToString("N"), inwardPaymentId });
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return response.StatusCode == HttpStatusCode.OK ? OutcomeOf(json.RootElement) : json.RootElement.GetProperty("kind").GetString()!;
    }

    /// <summary>Asks for a settlement window, and gives back its number.</summary>
    public async Task<int> AskForWindow() =>
        (await AskOperator("payments/settlement-windows", new { requestId = Guid.NewGuid().ToString("N") })).GetProperty("windowNumber").GetInt32();

    /// <summary>A settlement window as an operator reads it.</summary>
    public Task<JsonElement> ReadWindow(int number) => ReadOperator($"payments/settlement-windows/{number}");

    /// <summary>Reads an operator route.</summary>
    private async Task<JsonElement> ReadOperator(string path)
    {
        using var response = await _operator!.GetAsync($"/operator/{path}");
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), text);
        using var json = JsonDocument.Parse(text);
        return json.RootElement.Clone();
    }

    /// <summary>Reads a window until it has the state, and gives back what was read last.</summary>
    public async Task<JsonElement> WindowOnceItIs(string state, int number, TimeSpan? within = null)
    {
        var limit = within ?? Waiting.Limit;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            var window = await ReadWindow(number);
            if (window.GetProperty("state").GetString() == state)
            {
                return window;
            }

            if (clock.Elapsed >= limit)
            {
                throw new TimeoutException($"The settlement window {number} is not {state} after {limit.TotalSeconds} seconds: {window}\n{Worker.Output}");
            }

            await Task.Delay(200);
        }
    }

    /// <summary>Asks for a settlement window, and waits until it is settled.</summary>
    public async Task SettleAWindow(TimeSpan? within = null) => await WindowOnceItIs("settled", await AskForWindow(), within);

    /// <summary>A new account of the backend with a feed, given to a corporate customer.</summary>
    public async Task<ITestAccount> ServedAccount(string currency = "NZD", string customer = First, bool oldEnough = false, bool paysInterest = false)
    {
        var account = await Backend.NewAccount(currency, oldEnough, paysInterest);
        await StartFeed(account);
        await Give(account, customer);
        return account;
    }

    /// <summary>
    /// A reference consumer of an account, with the credential that a corporate customer was issued first. It holds its ids with
    /// the other consumers of the run, or by itself: an account that was given to another has a second reader of the same entries.
    /// One that only reads knows no instruction. Its requests may go through something of the test's, which ends in <see cref="Send(HttpRequestMessage)"/>.
    /// </summary>
    public ReferenceConsumer Consumer(
        string account, string customer = First, RunIds? ids = null, bool onlyReads = false, Func<HttpRequestMessage, Task<HttpResponseMessage>>? through = null) =>
        new(through ?? Send, account, _secrets[customer], ids ?? Ids, onlyReads);

    /// <summary>Sends a request of a reference consumer, as it is, and passes the response through the check.</summary>
    public Task<HttpResponseMessage> Send(HttpRequestMessage request) => Send(request.Headers.Authorization, request, OperationOf(request));

    /// <summary>
    /// Sends a request with the credential that a corporate customer was issued first, and passes the response through the check (CH1 R27, CH3 R33). The
    /// operation is the operationId of the one the request is for, or null when it is for none.
    /// </summary>
    public Task<HttpResponseMessage> Send(string customer, HttpRequestMessage request, string? operation) =>
        Send(new AuthenticationHeaderValue("Bearer", _secrets[customer]), request, operation);

    /// <summary>The same, with any header Authorization, or with none.</summary>
    public async Task<HttpResponseMessage> Send(AuthenticationHeaderValue? authorization, HttpRequestMessage request, string? operation)
    {
        request.Headers.Authorization = authorization;
        return await Checked(await Api.Client.SendAsync(request), $"{request.Method} {request.RequestUri}", operation);
    }

    /// <summary>
    /// The same for a request with no body that is sent byte for byte: its method and its path go out as they are written here
    /// (CH11 R19).
    /// </summary>
    public async Task<HttpResponseMessage> SendAsWritten(string customer, string method, string path, string? operation) => await Checked(
        await WrittenByHand.Send(Api.Client.BaseAddress!, method, path, $"Authorization: Bearer {_secrets[customer]}"), $"{method} {path}", operation);

    private async Task<HttpResponseMessage> Checked(HttpResponseMessage response, string request, string? operation)
    {
        var failures = await Check.Check(response, operation);
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(failures, Is.Empty, $"{request}:\n{string.Join("\n", failures)}\n{text}");
        Assert.That(_everySecret.Append(_operatorSecret).Where(secret => text.Contains(secret, StringComparison.Ordinal)), Is.Empty, "a secret in a response");
        Assert.That(text, Does.Not.Match("MB-[0-9a-f]{32}"), "a booking reference in a response");
        Assert.That(_left.Append(Backend).Where(its => text.Contains(its.Settings["Backend__Name"], StringComparison.OrdinalIgnoreCase)), Is.Empty, "the name of a backend in a response");
        Assert.That(text, Does.Not.Contain("window").IgnoreCase, "a settlement window in a response");
        Assert.That(PortReasons.Where(reason => text.Contains(reason, StringComparison.Ordinal)), Is.Empty, "a reason of the backend port in a response");
        Assert.That(_inwardPaymentIds.Keys.Where(id => text.Contains(id, StringComparison.Ordinal)), Is.Empty, "an inward payment id in a response");
        return response;
    }

    /// <summary>One check of a host's /health, or null when it has none of the name.</summary>
    public static JsonElement? HealthCheck(JsonElement health, string name) =>
        health.GetProperty("checks").EnumerateArray().Where(check => check.GetProperty("name").GetString() == name).Select(check => (JsonElement?)check).FirstOrDefault();

    /// <summary>Asks /health of a host until one of its checks has the status, and fails with the last answer when it never has.</summary>
    public static async Task WaitForHealth(HostProcess host, string check, string status)
    {
        var (code, body) = await host.HealthOnce(health => HealthCheck(health, check)?.GetProperty("status").GetString() == status, Waiting.Limit);
        using var json = JsonDocument.Parse(body);
        Assert.That(HealthCheck(json.RootElement, check)?.GetProperty("status").GetString(), Is.EqualTo(status), $"{check}: {body}");
        Assert.That(code, Is.EqualTo(HttpStatusCode.OK), body);
    }

    public async ValueTask DisposeAsync()
    {
        _operator?.Dispose();
        foreach (var host in new[] { _api, _worker })
        {
            if (host is not null)
            {
                await host.DisposeAsync();
            }
        }

        foreach (var backend in _left.Append(Backend))
        {
            await backend.DisposeAsync();
        }

        await _database.DisposeAsync();
    }

    private async Task<IssuedCredential> Make(string customer)
    {
        await Operate("corporate-customers", new { corporateCustomerId = customer }, "made");
        var issued = await Issue(customer);
        _secrets[customer] = issued.Secret;
        return issued;
    }

    private async Task Operate(string path, object body, string outcome) =>
        Assert.That((await AskOperator($"channels/{path}", body)).GetProperty("outcome").GetString(), Is.EqualTo(outcome), path);

    /// <summary>Sends a request to an operator route, and gives back its result.</summary>
    private async Task<JsonElement> AskOperator(string path, object body)
    {
        using var response = await _operator!.PostAsJsonAsync($"/operator/{path}", body);
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"{path}: {text}\n{Api.Output}");
        using var json = JsonDocument.Parse(text);
        return json.RootElement.Clone();
    }

    private static string OutcomeOf(JsonElement body) =>
        body.GetProperty("outcome").GetString() + (body.TryGetProperty("state", out var state) ? $" {state.GetString()}" : "");

    /// <summary>The operationId of a request of the reference consumer.</summary>
    internal static string OperationOf(HttpRequestMessage request) =>
        request.RequestUri!.OriginalString.Contains("/statements/", StringComparison.Ordinal) ? GetStatement
        : request.Method != HttpMethod.Post ? ListEntries
        : request.RequestUri.OriginalString.EndsWith("/return-instructions", StringComparison.Ordinal) ? SendReturnInstruction
        : SendPaymentInstruction;

    /// <summary>What both hosts are given.</summary>
    private Dictionary<string, string> Variables() => new(Backend.Settings)
    {
        ["ConnectionStrings__Core"] = _database.Core,
        ["ConnectionStrings__Channels"] = _database.Channels,
        ["ConnectionStrings__Payments"] = _database.Payments,
        ["Bank__TimeZone"] = "Pacific/Auckland",
        ["Channels__BackendWatch__Interval"] = EverySecond,
    };

    private static async Task IsAlive(string name, HostProcess host)
    {
        if (!await host.WaitUntilAlive())
        {
            throw new InvalidOperationException($"{name} did not start. It wrote:\n{host.Output}");
        }
    }

    private static async Task Stop(HostProcess host)
    {
        host.Terminate();
        await host.WaitForExit(Waiting.Limit);
        await host.DisposeAsync();
    }

    private static string Secret() => RandomNumberGenerator.GetString("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", 32);
}
