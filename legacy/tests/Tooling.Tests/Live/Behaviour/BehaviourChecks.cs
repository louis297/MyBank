using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG6 R1 to R6: the ground of the behaviour checks, live checks that write. A check runs only when both variables say
/// so (R2), against a Fineract whose business date is in December 2026 from the 4th on (R3). It writes only to
/// customers and accounts it opens for itself, with external ids that begin with <c>CHK-</c> (R4), on the products of
/// the legacy bank and the two check products (R5), and it never moves the business date (R6). It uses the real client
/// for every request the client can send; a request with a key, or whose headers or exact text it reads, it sends
/// itself (R1).
/// </summary>
public abstract class BehaviourChecks
{
    /// <summary>R2: the second variable, without which no behaviour check runs.</summary>
    public const string Writes = "MYBANK_LEGACY_TEST_FINERACT_WRITES";

    /// <summary>R3: the business dates a check can run on.</summary>
    public static readonly DateOnly FirstDateNeeded = new(2026, 12, 4);

    public static readonly DateOnly LastDateNeeded = new(2026, 12, 31);

    protected static readonly DateOnly November1 = new(2026, 11, 1);

    protected const string DateFormat = "yyyy-MM-dd";

    private const string ValidationErrors = "validation.msg.validation.errors.exist";

    private SocketsHttpHandler _network = null!;
    private Uri _api = null!;
    private string _password = null!;

    protected FineractClient Client { get; private set; } = null!;

    /// <summary>Fineract's business date, read before anything is written.</summary>
    protected DateOnly Today { get; private set; }

    /// <summary>Fineract's id of each product, by short name.</summary>
    protected Dictionary<string, long> Products { get; private set; } = null!;

    protected long PaymentType { get; private set; }

    /// <summary>
    /// R2: why a behaviour check is skipped, or null when it runs. <paramref name="environment"/> gives the value of a
    /// variable.
    /// </summary>
    public static string? SkipReason(Func<string, string?> environment)
    {
        if (LiveChecks.Look(LiveChecks.DefaultBank, environment).Skipped is { } skipped)
        {
            return skipped;
        }

        return environment(Writes) == "yes"
            ? null
            : $"A behaviour check writes to Fineract: it runs only when {Writes} holds yes, beside {LiveChecks.Variable}. " +
              "Run it against a baseline that may be written to (see legacy/README.md).";
    }

    [SetUp]
    public async Task FindFineract()
    {
        if (SkipReason(Environment.GetEnvironmentVariable) is { } reason)
        {
            Assert.Ignore(reason);
        }

        var origin = LiveChecks.AddressOrSkip(LiveChecks.DefaultBank);
        _network = new SocketsHttpHandler();
        _api = new Uri(origin, "/fineract-provider/api/v1");
        _password = LiveChecks.StoreApiPassword();
        Client = new FineractClient(_network, TimeProvider.System, _api, "default", "mifos", _password);

        Today = await Booking.ReadBusinessDate(Client);
        if (Today < FirstDateNeeded || Today > LastDateNeeded)
        {
            Assert.Fail(
                $"Fineract's business date is {Text(Today)}. A behaviour check needs one from {Text(FirstDateNeeded)} to " +
                $"{Text(LastDateNeeded)}, such as the baseline's 2026-12-06, and wrote nothing.");
        }

        Products = await Booking.ReadProducts(Client);
        PaymentType = await Booking.ReadPaymentType(Client) ?? throw new InvalidOperationException("Fineract has no payment type Money Transfer.");
    }

    [TearDown]
    public void Close() => _network?.Dispose();

    protected static string Text(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    // ---- Ids (R4) ----

    /// <summary>Eight hexadecimal digits, drawn for the purpose.</summary>
    protected static string Draw() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));

    /// <summary>A new external id of a transaction, <c>CHK-T-h</c>.</summary>
    protected static string NewTransactionId() => "CHK-T-" + Draw();

    /// <summary>A new key, <c>CHK-K-h</c>.</summary>
    protected static string NewKey() => "CHK-K-" + Draw();

    // ---- Customers and accounts ----

    /// <summary>A check account, with the ids Fineract gave it and its customer.</summary>
    protected sealed record CheckAccount(string ExternalId, long Id, long ClientId, string CustomerExternalId)
    {
        public string Path => $"/savingsaccounts/external-id/{ExternalId}";
    }

    protected static JsonObject CustomerBody(string externalId, DateOnly date) => new()
    {
        ["officeId"] = ReferenceData.OfficeId,
        ["legalFormId"] = 1,
        ["firstname"] = "Check",
        ["lastname"] = "Customer",
        ["externalId"] = externalId,
        ["active"] = true,
        ["activationDate"] = Text(date),
        ["submittedOnDate"] = Text(date),
        ["dateFormat"] = DateFormat,
        ["locale"] = "en",
    };

    protected JsonObject AccountBody(long clientId, string product, string externalId, DateOnly date) => new()
    {
        ["clientId"] = clientId,
        ["productId"] = Products[product],
        ["externalId"] = externalId,
        ["submittedOnDate"] = Text(date),
        ["dateFormat"] = DateFormat,
        ["locale"] = "en",
    };

    /// <summary>Creates a check customer, active from <paramref name="date"/>, and gives back its id and external id.</summary>
    protected async Task<(long Id, string ExternalId)> OpenCustomer(DateOnly date)
    {
        var externalId = "CHK-C-" + Draw();
        var created = await Write("/clients", CustomerBody(externalId, date));
        return (Json.Long(created, "clientId") ?? Json.Long(created, "resourceId")!.Value, externalId);
    }

    /// <summary>
    /// Opens a new check account on <paramref name="product"/>, for a new check customer, both dated
    /// <paramref name="date"/> (2026-11-01 when none is given): submitted, approved and activated that day.
    /// </summary>
    protected async Task<CheckAccount> OpenAccount(string product = "SNZD", DateOnly? date = null)
    {
        var day = date ?? November1;
        var (clientId, customer) = await OpenCustomer(day);
        return await OpenAccountFor(clientId, customer, product, day);
    }

    /// <summary>Opens a new check account on <paramref name="product"/> for a check customer.</summary>
    protected async Task<CheckAccount> OpenAccountFor(long clientId, string customer, string product, DateOnly day)
    {
        var externalId = "CHK-A-" + Draw();
        var created = await Write("/savingsaccounts", AccountBody(clientId, product, externalId, day));
        var account = new CheckAccount(externalId, Json.Long(created, "savingsId") ?? Json.Long(created, "resourceId")!.Value, clientId, customer);
        await Write($"{account.Path}?command=approve", Dated("approvedOnDate", day));
        await Write($"{account.Path}?command=activate", Dated("activatedOnDate", day));
        return account;
    }

    private static JsonObject Dated(string field, DateOnly date) => new()
    {
        [field] = Text(date),
        ["dateFormat"] = DateFormat,
        ["locale"] = "en",
    };

    // ---- Transactions ----

    /// <summary>The body of a deposit or a withdrawal, as LG3 gives it.</summary>
    protected JsonObject MoneyBody(DateOnly date, JsonNode? amount, string? externalId) => new()
    {
        ["transactionDate"] = Text(date),
        ["transactionAmount"] = amount,
        ["paymentTypeId"] = PaymentType,
        ["externalId"] = externalId,
        ["dateFormat"] = DateFormat,
        ["locale"] = "en",
    };

    protected Task<FineractResult> TryDeposit(CheckAccount account, decimal amount, DateOnly? date = null, string? externalId = null) =>
        Client.Send(HttpMethod.Post, $"{account.Path}/transactions?command=deposit", MoneyBody(date ?? November1, amount, externalId ?? NewTransactionId()));

    protected Task<FineractResult> TryWithdraw(CheckAccount account, decimal amount, DateOnly? date = null, string? externalId = null) =>
        Client.Send(HttpMethod.Post, $"{account.Path}/transactions?command=withdrawal", MoneyBody(date ?? November1, amount, externalId ?? NewTransactionId()));

    /// <summary>A deposit that must be answered. Gives back the id of the transaction.</summary>
    protected async Task<long> Deposit(CheckAccount account, decimal amount, DateOnly? date = null, string? externalId = null) =>
        Json.Long(Answered(await TryDeposit(account, amount, date, externalId), "deposit"), "resourceId")!.Value;

    /// <summary>A withdrawal that must be answered. Gives back the id of the transaction.</summary>
    protected async Task<long> Withdraw(CheckAccount account, decimal amount, DateOnly? date = null, string? externalId = null) =>
        Json.Long(Answered(await TryWithdraw(account, amount, date, externalId), "withdrawal"), "resourceId")!.Value;

    protected Task<FineractResult> TryHold(CheckAccount account, decimal amount, DateOnly date, string externalId) =>
        Client.Send(HttpMethod.Post, $"{account.Path}/transactions?command=holdAmount", new JsonObject
        {
            ["transactionDate"] = Text(date),
            ["transactionAmount"] = amount,
            ["reasonForBlock"] = externalId,
            ["externalId"] = externalId,
            ["dateFormat"] = DateFormat,
            ["locale"] = "en",
        });

    protected Task<FineractResult> TryRelease(CheckAccount account, string holdExternalId, string externalId) =>
        Client.Send(HttpMethod.Post, $"{account.Path}/transactions/external-id/{holdExternalId}?command=releaseAmount", new JsonObject
        {
            ["externalId"] = externalId,
            ["transactionDate"] = Text(Today),
            ["dateFormat"] = DateFormat,
            ["locale"] = "en",
        });

    /// <summary>A transaction command, <c>undo</c> or <c>reverse</c>, on a transaction named by its external id.</summary>
    protected Task<FineractResult> TransactionCommand(CheckAccount account, string externalId, string command) =>
        Client.Send(HttpMethod.Post, $"{account.Path}/transactions/external-id/{externalId}?command={command}", new JsonObject());

    /// <summary>A transaction command on a transaction named by its id.</summary>
    protected Task<FineractResult> TransactionCommand(CheckAccount account, long id, string command) =>
        Client.Send(HttpMethod.Post, $"{account.Path}/transactions/{id}?command={command}", new JsonObject());

    /// <summary>An account command, such as <c>postInterest</c> or <c>calculateInterest</c>, that must be answered.</summary>
    protected async Task<JsonElement> AccountCommand(CheckAccount account, string command) =>
        Answered(await Client.Send(HttpMethod.Post, $"{account.Path}?command={command}", new JsonObject()), command);

    protected Task<JsonElement> PostInterest(CheckAccount account) => AccountCommand(account, "postInterest");

    /// <summary>Sends <c>block</c>, <c>blockDebit</c> or <c>blockCredit</c>, each of which must have a reason (R72).</summary>
    protected Task<JsonElement> Block(CheckAccount account, string command) =>
        Write($"{account.Path}?command={command}", new JsonObject { ["reasonForBlock"] = "Check" });

    /// <summary>Asks Fineract to close the account on the business date, and to take its balance off it first (R23, R71).</summary>
    protected Task<FineractResult> TryClosePaid(CheckAccount account) => Client.Send(HttpMethod.Post, $"{account.Path}?command=close", new JsonObject
    {
        ["closedOnDate"] = Text(Today),
        ["withdrawBalance"] = true,
        ["paymentTypeId"] = PaymentType,
        ["dateFormat"] = DateFormat,
        ["locale"] = "en",
    });

    // ---- Reads ----

    /// <summary>A read that must be answered.</summary>
    protected async Task<JsonElement> Get(string path) => Answered(await Client.Send(HttpMethod.Get, path), "GET " + path);

    /// <summary>The account, with its transactions.</summary>
    protected Task<JsonElement> ReadAccount(CheckAccount account) => Get($"{account.Path}?associations=transactions");

    protected static JsonElement Summary(JsonElement account) => account.GetProperty("summary");

    protected static decimal Figure(JsonElement element, string name) => Json.Decimal(element, name) ?? 0m;

    protected async Task<decimal> Balance(CheckAccount account) => Figure(Summary(await Get(account.Path)), "accountBalance");

    /// <summary>One transaction, as Fineract gives it, with the fields a check reads.</summary>
    protected sealed record Tx(
        long Id, string Kind, DateOnly Date, DateOnly SubmittedOn, decimal Amount, decimal RunningBalance, bool Reversed,
        string? ExternalId, bool IsReversal, long OriginalId, long ReleaseId, string? Side)
    {
        public static Tx Read(JsonElement element) => new(
            Json.Long(element, "id")!.Value,
            Json.Text(Json.Property(element, "transactionType"), "code")!.Replace("savingsAccountTransactionType.", string.Empty, StringComparison.Ordinal),
            Json.Date(element, "date")!.Value,
            Json.Date(element, "submittedOnDate")!.Value,
            Json.Decimal(element, "amount") ?? 0m,
            Json.Decimal(element, "runningBalance") ?? 0m,
            Json.Bool(element, "reversed") == true,
            Json.Text(element, "externalId"),
            Json.Bool(element, "isReversal") == true,
            Json.Long(element, "originalTransactionId") ?? 0,
            Json.Long(element, "releaseTransactionId") ?? 0,
            Json.Text(element, "entryType"));
    }

    /// <summary>The account's transactions as the account lists them (<c>associations=transactions</c>), by id.</summary>
    protected async Task<List<Tx>> Listed(CheckAccount account)
    {
        var read = await ReadAccount(account);
        return Json.Property(read, "transactions") is { ValueKind: JsonValueKind.Array } list
            ? [.. list.EnumerateArray().Select(Tx.Read).OrderBy(tx => tx.Id)]
            : [];
    }

    /// <summary>The path of the search of an account's transactions, from 2026-10-01 to the business date.</summary>
    protected string SearchPath(CheckAccount account) =>
        $"{account.Path}/transactions/search?fromDate=2026-10-01&toDate={Text(Today)}&dateFormat={DateFormat}&locale=en&limit=200";

    /// <summary>The account's transactions as the search gives them, by id.</summary>
    protected async Task<List<Tx>> Searched(CheckAccount account)
    {
        var page = await Get(SearchPath(account));
        return [.. page.GetProperty("content").EnumerateArray().Select(Tx.Read).OrderBy(tx => tx.Id)];
    }

    protected async Task<Tx> TransactionById(CheckAccount account, long id) => Tx.Read(await Get($"{account.Path}/transactions/{id}"));

    /// <summary>One journal entry, with the fields a check reads.</summary>
    protected sealed record Entry(
        long Id, string GlCode, bool Debit, decimal Amount, DateOnly Date, DateOnly SubmittedOn, bool Reversed,
        bool Computed, decimal RunningBalance, string TransactionId, string Currency,
        long GlAccountId, string? EntityType, long? EntityId, bool HasDetails, long? DetailsTransactionId, string? DetailsKind)
    {
        /// <summary>What the entry adds to a liability account: its amount for a credit, and less its amount for a debit.</summary>
        public decimal Signed => Debit ? -Amount : Amount;

        public static Entry Read(JsonElement element) => new(
            Json.Long(element, "id")!.Value,
            Json.Text(element, "glAccountCode")!,
            Json.Text(Json.Property(element, "entryType"), "value") == "DEBIT",
            Json.Decimal(element, "amount") ?? 0m,
            Json.Date(element, "transactionDate")!.Value,
            Json.Date(element, "submittedOnDate")!.Value,
            Json.Bool(element, "reversed") == true,
            Json.Bool(element, "runningBalanceComputed") == true,
            Json.Decimal(element, "organizationRunningBalance") ?? 0m,
            Json.Text(element, "transactionId")!,
            Json.Text(Json.Property(element, "currency"), "code")!,
            Json.Long(element, "glAccountId") ?? 0,
            Json.Text(Json.Property(element, "entityType"), "value"),
            Json.Long(element, "entityId"),
            Json.Property(element, "transactionDetails") is not null,
            Json.Long(Json.Property(element, "transactionDetails"), "transactionId"),
            Json.Text(Json.Property(Json.Property(element, "transactionDetails"), "transactionType"), "code")
                ?.Replace("savingsAccountTransactionType.", string.Empty, StringComparison.Ordinal));
    }

    /// <summary>The journal entries of one savings transaction, by id.</summary>
    protected async Task<List<Entry>> JournalEntries(long transactionId)
    {
        var page = await Get($"/journalentries?transactionId=S{transactionId}&orderBy=id&sortOrder=ASC&limit=100&runningBalance=true");
        return [.. page.GetProperty("pageItems").EnumerateArray().Select(Entry.Read).OrderBy(entry => entry.Id)];
    }

    /// <summary>
    /// R67: one read of the journal of a savings account on one GL account, by id, from <paramref name="offset"/>, of
    /// at most <paramref name="limit"/> entries, with <c>transactionDetails</c> when asked. Gives back Fineract's count
    /// of all the entries the two filters match, and the entries in the order Fineract gave them.
    /// </summary>
    protected async Task<(long Total, List<Entry> Entries)> AccountJournal(long savingsId, long glAccountId, int offset, int limit, bool details = false)
    {
        var page = await Get(
            $"/journalentries?savingsId={savingsId}&glAccountId={glAccountId}&orderBy=id&sortOrder=ASC&offset={offset}&limit={limit}" +
            (details ? "&transactionDetails=true" : string.Empty));
        return (Json.Long(page, "totalFilteredRecords") ?? -1, [.. page.GetProperty("pageItems").EnumerateArray().Select(Entry.Read)]);
    }

    /// <summary>Fineract's id of each GL account, by <c>glCode</c>.</summary>
    protected async Task<Dictionary<string, long>> GlAccountIds() =>
        (await Get("/glaccounts")).EnumerateArray().ToDictionary(account => account.GetProperty("glCode").GetString()!, account => account.GetProperty("id").GetInt64());

    /// <summary>
    /// The figure of a GL account in Fineract's report <c>Trial Balance Table</c> up to the business date (LG5): the one
    /// of its two figures that is not null.
    /// </summary>
    protected async Task<decimal> TrialBalanceFigure(string code)
    {
        var rows = await Get($"/runreports/Trial%20Balance%20Table?R_officeId=1&R_startDate=2009-01-01&R_endDate={Text(Today)}&genericResultSet=false");
        var row = rows.EnumerateArray().Single(row => row.GetProperty("glcode").GetString() == code);
        return (Json.Decimal(row, "debit") ?? Json.Decimal(row, "credit"))!.Value;
    }

    // ---- Jobs ----

    /// <summary>
    /// Starts a job and waits until it is not running and has a run later than the one before, every half second for
    /// at most two minutes, as an advance waits for <c>ACC_RBAL</c> (LG4 R11). Gives back the job as it then is.
    /// </summary>
    protected async Task<Job> RunJob(string shortName)
    {
        var path = $"/jobs/short-name/{shortName}";
        var before = Job.Read(await Get(path));
        Answered(await Client.Send(HttpMethod.Post, $"{path}?command=executeJob"), "executeJob " + shortName);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            var job = Job.Read(await Get(path));
            if (!job.Running && job.HasRunAfter(before.Version))
            {
                return job;
            }

            if (TimeProvider.System.GetElapsedTime(started) > TimeSpan.FromMinutes(2))
            {
                Assert.Fail($"The run of {shortName} had not ended within two minutes.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500));
        }
    }

    // ---- The check products (R5) ----

    /// <summary>
    /// R5: the id of a check product, <c>K5NZ</c>, <c>KMNZ</c> or <c>KRNZ</c>. One that is missing is created, as
    /// <c>SNZD</c> is (LG2 R7 to R9), but for its name, its short name and, for the first two, its one field.
    /// </summary>
    protected async Task<long> CheckProduct(string shortName)
    {
        if (Products.TryGetValue(shortName, out var found))
        {
            return found;
        }

        var savings = ReferenceData.Products.Single(product => product.ShortName == "SNZD");
        var held = await Get($"/savingsproducts/{Products["SNZD"]}");
        var body = new JsonObject
        {
            ["name"] = shortName switch
            {
                "K5NZ" => "Check product, 5% (NZD)",
                "KMNZ" => "Check product, multiples of 5 (NZD)",
                "KRNZ" => "Check product, rate changed (NZD)",
                _ => throw new ArgumentOutOfRangeException(nameof(shortName), shortName, "There is no such check product."),
            },
            ["shortName"] = shortName,
            ["currencyCode"] = savings.Currency,
            ["digitsAfterDecimal"] = savings.DecimalPlaces,
            ["nominalAnnualInterestRate"] = shortName == "K5NZ" ? 5m : savings.NominalAnnualInterestRate,
            ["interestCompoundingPeriodType"] = ReferenceData.ProductTerms.InterestCompoundingPeriodType,
            ["interestPostingPeriodType"] = ReferenceData.ProductTerms.InterestPostingPeriodType,
            ["interestCalculationType"] = ReferenceData.ProductTerms.InterestCalculationType,
            ["interestCalculationDaysInYearType"] = ReferenceData.ProductTerms.InterestCalculationDaysInYearType,
            ["accountingRule"] = ReferenceData.ProductTerms.AccountingRule,
        };
        foreach (var mapping in ReferenceData.Mappings)
        {
            body[mapping.RequestField] = held.GetProperty("accountingMappings").GetProperty(mapping.AnswerField).GetProperty("id").GetInt64();
        }

        body["withHoldTax"] = true;
        body["taxGroupId"] = held.GetProperty("taxGroup").GetProperty("id").GetInt64();
        if (shortName == "KMNZ")
        {
            body["inMultiplesOf"] = 5;
        }

        body["locale"] = "en";
        var id = Json.Long(await Write("/savingsproducts", body), "resourceId")!.Value;
        Products[shortName] = id;
        return id;
    }

    // ---- Requests a check sends itself (R1) ----

    /// <summary>A response read whole: its status, whether it came from Fineract's cache, and its exact bytes.</summary>
    protected sealed record Raw(int Status, bool FromCache, byte[] Body)
    {
        public string Text => Encoding.UTF8.GetString(Body);

        public JsonElement Json => JsonDocument.Parse(Body).RootElement.Clone();
    }

    /// <summary>
    /// R1: sends a request as the client does, with the same address, tenant and credential, and with the header
    /// <c>Idempotency-Key</c> when <paramref name="key"/> is given.
    /// </summary>
    protected async Task<Raw> SendRaw(HttpMethod method, string path, JsonNode? body = null, string? key = null)
    {
        using var http = new HttpClient(_network, disposeHandler: false) { Timeout = FineractClient.TimeLimit };
        using var request = new HttpRequestMessage(method, _api.AbsoluteUri.TrimEnd('/') + path);
        request.Headers.Add("Fineract-Platform-TenantId", "default");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("mifos:" + _password)));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        using var response = await http.SendAsync(request);
        var fromCache = response.Headers.TryGetValues("x-served-from-cache", out var values) && values.Contains("true");
        return new Raw((int)response.StatusCode, fromCache, await response.Content.ReadAsByteArrayAsync());
    }

    // ---- Answers and refusals ----

    /// <summary>A write that must be answered.</summary>
    protected async Task<JsonElement> Write(string path, JsonNode? body) => Answered(await Client.Send(HttpMethod.Post, path, body), "POST " + path);

    protected static JsonElement Answered(FineractResult result, string what) => result switch
    {
        Answer answer => answer.Body,
        Refusal refusal => throw new AssertionException($"{what}: expected an answer, and {refusal}"),
        _ => throw new InvalidOperationException(),
    };

    /// <summary>A refusal with the status and the error code at the top, and with each entry given among its entries.</summary>
    protected static Refusal AssertRefused(FineractResult result, int status, string code, params string[] entries)
    {
        Assert.That(result, Is.InstanceOf<Refusal>(), $"expected a refusal, and got {result}");
        var refusal = (Refusal)result;
        Assert.That((refusal.Status, refusal.Code), Is.EqualTo((status, code)), refusal.ToString());
        Assert.That(refusal.Entries.Select(entry => entry.Code), Is.SupersetOf(entries), refusal.ToString());
        return refusal;
    }

    /// <summary>"Refused with the status 400 and the entry X" (LG6, "Rules").</summary>
    protected static Refusal AssertInvalid(FineractResult result, params string[] entries) =>
        AssertRefused(result, 400, ValidationErrors, entries);

    /// <summary>R9: refused for lack of money.</summary>
    protected static Refusal AssertLackOfMoney(FineractResult result) =>
        AssertRefused(result, 403, "validation.msg.domain.rule.violation", "error.msg.savingsaccount.transaction.insufficient.account.balance");

    /// <summary>R24: a broken constraint of Fineract's database.</summary>
    protected static Refusal AssertIntegrity(FineractResult result) =>
        AssertRefused(result, 403, "error.msg.data.integrity.issue");
}
