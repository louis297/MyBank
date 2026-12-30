using System.Globalization;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG3, "Test list": a stand-in for Fineract that holds a bank. It holds a business date, the four products and the
/// payment type, and the customers, accounts and transactions it was given. It answers every read of the LG3 spec in
/// the shapes under "Routes and wire shapes", from what it holds, and every write as Fineract 1.16.1 did, and it then
/// holds what the write made. A test fills it with the plans of business dates, or the first steps of one; it may
/// change one thing it holds, and make one write end in a refusal or in no response, with or without the write
/// taking effect. It counts how many requests are under way at once.
/// </summary>
public sealed class FakeBank
{
    public const string ApiPath = "/fineract-provider/api/v1";

    public const string Deposit = "savingsAccountTransactionType.deposit";
    public const string Withdrawal = "savingsAccountTransactionType.withdrawal";
    public const string OnHold = "savingsAccountTransactionType.onHold";
    public const string Release = "savingsAccountTransactionType.release";
    public const string InterestPosting = "savingsAccountTransactionType.interestPosting";
    public const string WithholdTax = "savingsAccountTransactionType.withholdTax";
    public const string FeeDeduction = "savingsAccountTransactionType.feeDeduction";

    /// <summary>The kinds the stand-in gives the <c>entryType</c> DEBIT. Every other kind is a CREDIT.</summary>
    public static readonly IReadOnlySet<string> DebitKinds = new HashSet<string> { Withdrawal, WithholdTax, FeeDeduction };

    /// <summary>A hold and a release move no money.</summary>
    public static bool MovesMoney(Transaction transaction) =>
        !transaction.Reversed && !transaction.Uncounted && transaction.Code is not (OnHold or Release);

    public sealed class Customer
    {
        public long Id { get; set; }

        public required string ExternalId { get; init; }

        /// <summary>Whether Fineract holds the external id. One of the test's own making may have none; it is still kept under it.</summary>
        public bool HasExternalId { get; set; } = true;

        /// <summary>1 for a person, 2 for an entity, 0 for a customer with no legal form.</summary>
        public int LegalForm { get; set; }

        public string? FirstName { get; set; }

        public string? LastName { get; set; }

        public string? FullName { get; set; }

        public bool Active { get; set; } = true;

        public DateOnly ActivationDate { get; set; }

        public long OfficeId { get; set; } = 1;

        /// <summary>The customer's identifiers, each with its type (LG6 R73).</summary>
        public List<Identifier> Identifiers { get; } = [];
    }

    /// <summary>A client identifier: the name of its type, and its key.</summary>
    public sealed class Identifier
    {
        public long Id { get; init; }

        public required string Type { get; init; }

        public required string Key { get; set; }
    }

    public sealed class Account
    {
        public long Id { get; set; }

        public required string ExternalId { get; init; }

        /// <summary>Whether Fineract holds the external id. One of the test's own making may have none; it is still kept under it.</summary>
        public bool HasExternalId { get; set; } = true;

        public long ClientId { get; set; }

        public long ProductId { get; set; }

        public int Status { get; set; } = 100;

        /// <summary>The rate the account was opened with, that of its product then (LG6 R74).</summary>
        public decimal Rate { get; set; }

        public DateOnly SubmittedOn { get; set; }

        public DateOnly? ApprovedOn { get; set; }

        public DateOnly? ActivatedOn { get; set; }

        public DateOnly? ClosedOn { get; set; }

        /// <summary>Fineract's command that blocked the account, which is also its field of <c>subStatus</c> (LG6 R72); null when it is not blocked.</summary>
        public string? Blocked { get; set; }

        public List<Transaction> Transactions { get; } = [];

        /// <summary>The interest earned and not yet posted that a test sets, and the date Fineract worked it out as at.</summary>
        public decimal InterestNotPosted { get; set; }

        public DateOnly? InterestAsAt { get; set; }

        /// <summary>
        /// The balance that a statement of <c>corrupt</c> wrote, which the stand-in serves until it books money on the
        /// account or works out its interest (LG6 R82, R83); null for the balance that its transactions give.
        /// </summary>
        public decimal? WrittenBalance { get; set; }

        /// <summary>What a test adds to the balance the account gives, apart from its transactions.</summary>
        public decimal BalanceShift { get; set; }

        /// <summary>The credits less the debits of the transactions that move money.</summary>
        public decimal Balance => Transactions.Where(MovesMoney).Sum(transaction => DebitKinds.Contains(transaction.Code) ? -transaction.Amount : transaction.Amount);

        public decimal OnHoldAmount => Transactions
            .Where(transaction => transaction.Code == OnHold && !transaction.Reversed && transaction.ReleaseTransactionId == 0)
            .Sum(transaction => transaction.Amount);
    }

    public sealed class Transaction
    {
        public long Id { get; set; }

        public required string Code { get; set; }

        public decimal Amount { get; set; }

        public DateOnly Date { get; set; }

        /// <summary>The <c>submittedOnDate</c>, when it is not <see cref="Date"/>.</summary>
        public DateOnly? SubmittedOn { get; set; }

        public string? ExternalId { get; set; }

        public bool Reversed { get; set; }

        /// <summary>A transaction of the test's own that the account's balance does not count, and that has no journal entry.</summary>
        public bool Uncounted { get; set; }

        public long ReleaseTransactionId { get; set; }
    }

    /// <summary>
    /// A journal entry of the stand-in's GL (LG5, "Test list"): one side of a deposit, a withdrawal, an interest
    /// posting above zero or a withheld tax, or an entry of a test's own making.
    /// </summary>
    public sealed class JournalEntry
    {
        public long Id { get; init; }

        public required string GlCode { get; init; }

        public DateOnly Date { get; init; }

        public bool Debit { get; init; }

        public decimal Amount { get; init; }
    }

    /// <summary>What a test makes of one write: a response of its own, or no response, with or without effect.</summary>
    public sealed record Interference(HttpResponseMessage? Response, bool TakesEffect)
    {
        public static Interference Refused(int status, string code, string? entry = null) => new(FakeBank.Refusal(status, code, entry), false);

        public static Interference NoResponse(bool takesEffect) => new(null, takesEffect);
    }

    private readonly CannedHandler _handler;
    private readonly object _gate = new();
    private int _inFlight;
    private long _nextClientId = 501;
    private long _nextAccountId = 701;
    private long _nextTransactionId = 901;
    private long _nextIdentifierId = 1;

    public FakeBank(CannedHandler handler)
    {
        _handler = handler;
        handler.Respond = async (sent, _) =>
        {
            lock (_gate)
            {
                _inFlight++;
                MostInFlight = Math.Max(MostInFlight, _inFlight);
            }

            try
            {
                await Task.Yield();
                return Answer(sent);
            }
            finally
            {
                lock (_gate)
                {
                    _inFlight--;
                }
            }
        };
    }

    /// <summary>A job of the image, as the stand-in holds it (LG4).</summary>
    public sealed class Job
    {
        public int Id { get; init; }

        public required string ShortName { get; init; }

        public required string DisplayName { get; init; }

        public required string Cron { get; init; }

        public bool Active { get; set; }

        public bool Running { get; set; }

        public int? Version { get; set; }

        public string? Status { get; set; }

        public string? ErrorMessage { get; set; }

        public string? Trigger { get; set; }

        /// <summary>
        /// How many more reads show a run that was started as running, before it ends; null for a job that runs and
        /// was not started by a request (it never ends).
        /// </summary>
        public int? RemainingReads { get; set; }

        /// <summary>How many times it was started by a request.</summary>
        public int Started { get; set; }
    }

    /// <summary>How many times <c>postInterest</c> was asked of each account, by Fineract's id.</summary>
    public Dictionary<long, int> InterestRequests { get; } = [];

    /// <summary>The interest postings the stand-in holds: one for each account and date on which Fineract posts interest.</summary>
    public HashSet<(long Account, DateOnly Date)> InterestPostings { get; } = [];

    /// <summary>The figure that <c>calculateInterest</c> gives an account. It is of the test's own making: the stand-in works out no interest.</summary>
    public Func<Account, decimal> WorkedOutInterest { get; set; } = _ => 1.23m;

    /// <summary>
    /// LG6 R48, R83, R84: what <c>calculateInterest</c> does to an account. An active one that has held money on a savings
    /// product gets a figure as at the business date, and any balance that was written is put right. Any other is answered
    /// and stays as it is.
    /// </summary>
    private void CalculateInterest(Account account)
    {
        if (account.Status != 300)
        {
            return;
        }

        account.WrittenBalance = null;
        var corporate = account.ProductId == Products["CNZD"] || account.ProductId == Products["CUSD"];
        if (!corporate && account.Transactions.Any(MovesMoney))
        {
            account.InterestNotPosted = WorkedOutInterest(account);
            account.InterestAsAt = BusinessDate;
        }
    }

    /// <summary>For how many reads a job that is started is shown as running. By default none: it ends at the first read.</summary>
    public int RunningReads { get; set; }

    /// <summary>How a run that a request started ends, by the business date: its status and error message.</summary>
    public Func<DateOnly?, (string Status, string? Message)> JobOutcome { get; set; } = _ => ("success", null);

    /// <summary>Makes a job be running already, as if something else had started it. It does not end.</summary>
    public void RunsAlready(string shortName)
    {
        var job = JobNamed(shortName)!;
        job.Running = true;
        job.RemainingReads = null;
    }

    /// <summary>A read of a job that runs: it is shown as running, or it ends now with the next version.</summary>
    private void ReadRunning(Job job)
    {
        if (!job.Running || job.RemainingReads is not { } remaining)
        {
            return;
        }

        if (remaining > 0)
        {
            job.RemainingReads = remaining - 1;
            return;
        }

        var (status, message) = JobOutcome(BusinessDate);
        if (job.ShortName == "ACC_RBAL" && status == "success")
        {
            RunJob();
        }

        job.Running = false;
        job.RemainingReads = null;
        job.Version = (job.Version ?? 0) + 1;
        job.Status = status;
        job.ErrorMessage = message;
        job.Trigger = "application";
    }

    /// <summary>One <c>POST /businessdate</c>: the business date the stand-in held when it came, the type and the date asked for.</summary>
    public sealed record DateWrite(DateOnly? Held, string Type, DateOnly Asked);

    /// <summary>
    /// Whether the stand-in holds the reference data. A stand-in that was emptied (<see cref="Empty"/>) answers the
    /// reads of LG2 R12 from the image's canned answers, and takes the writes of the load.
    /// </summary>
    public bool ReferenceLoaded { get; private set; } = true;

    /// <summary>
    /// Makes the stand-in a new Fineract, as <c>remove</c> and <c>start</c> leave it: no reference data, the setting
    /// off, no business date, no customer and no account, and the jobs of the image.
    /// </summary>
    public void Empty()
    {
        lock (_gate)
        {
            ReferenceLoaded = false;
            BusinessDateEnabled = false;
            BusinessDate = null;
            Products.Clear();
            IdentifierTypes.Remove("IRD number");
            Customers.Clear();
            Accounts.Clear();
            InterestRequests.Clear();
            InterestPostings.Clear();
            Jobs.Clear();
            Jobs.AddRange(ImageJobs());
        }
    }

    private static readonly Dictionary<string, string> ImageReads = new()
    {
        ["configurations"] = "configurations",
        ["workingdays"] = "workingdays",
        ["offices"] = "offices",
        ["holidays"] = "holidays",
        ["currencies"] = "currencies",
        ["glaccounts"] = "glaccounts",
        ["taxes/component"] = "taxes-component",
        ["taxes/group"] = "taxes-group",
    };

    private long _nextResourceId = 301;

    /// <summary>The setting <c>enable-business-date</c>.</summary>
    public bool BusinessDateEnabled { get; set; } = true;

    /// <summary>The 41 jobs of the image, in the order of Fineract's list, 31 of them on.</summary>
    public List<Job> Jobs { get; } = [.. ImageJobs()];

    /// <summary>Every <c>POST /businessdate</c> the stand-in was sent, in order.</summary>
    public List<DateWrite> DateWrites { get; } = [];

    public Job? JobNamed(string shortName) => Jobs.SingleOrDefault(job => job.ShortName == shortName);

    /// <summary>Adds a job of the test's own, on, at the end of the list.</summary>
    public Job AddJob(string shortName, bool active = true)
    {
        var job = new Job { Id = Jobs.Max(held => held.Id) + 1, ShortName = shortName, DisplayName = $"A job named {shortName}", Cron = "0 1 0 1/1 * ? *", Active = active };
        Jobs.Add(job);
        return job;
    }

    /// <summary>Switches every job off.</summary>
    public void SwitchJobsOff() => Jobs.ForEach(job => job.Active = false);

    private static IEnumerable<Job> ImageJobs() =>
        from job in JsonNode.Parse(Canned.Text("bank/jobs"))!.AsArray()
        let run = job!["lastRunHistory"]
        select new Job
        {
            Id = (int)job["jobId"]!,
            ShortName = (string)job["shortName"]!,
            DisplayName = (string)job["displayName"]!,
            Cron = (string)job["cronExpression"]!,
            Active = (bool)job["active"]!,
            Version = (int?)run?["version"],
            Status = (string?)run?["status"],
            Trigger = (string?)run?["triggerType"],
        };

    /// <summary>A job in the shape of <c>GET /jobs</c>. One that is off has no <c>nextRunTime</c>, and one that never ran no <c>lastRunHistory</c>.</summary>
    private static JsonObject JobJson(Job job)
    {
        var json = new JsonObject { ["jobId"] = job.Id, ["displayName"] = job.DisplayName, ["shortName"] = job.ShortName };
        if (job.Active)
        {
            json["nextRunTime"] = "2026-12-20T11:00:00Z";
        }

        json["cronExpression"] = job.Cron;
        json["active"] = job.Active;
        json["currentlyRunning"] = job.Running;
        if (job.Version is { } version)
        {
            var run = new JsonObject
            {
                ["version"] = version,
                ["jobRunStartTime"] = "2026-12-20T01:45:27.991Z",
                ["jobRunEndTime"] = "2026-12-20T01:45:28.215Z",
                ["status"] = job.Status,
                ["triggerType"] = job.Trigger ?? "application",
            };
            if (job.ErrorMessage is { } message)
            {
                run["jobRunErrorMessage"] = message;
            }

            json["lastRunHistory"] = run;
        }

        return json;
    }

    /// <summary>Fineract's business date, or null when it has none.</summary>
    public DateOnly? BusinessDate { get; set; } = new DateOnly(2026, 11, 1);

    /// <summary>The products, by short name, with ids of the stand-in's own.</summary>
    public Dictionary<string, long> Products { get; } = new() { ["SNZD"] = 41, ["SUSD"] = 42, ["CNZD"] = 43, ["CUSD"] = 44 };

    /// <summary>The rate of each product, in percent a year, by short name.</summary>
    public Dictionary<string, decimal> Rates { get; } = ReferenceData.Products.ToDictionary(product => product.ShortName, product => product.NominalAnnualInterestRate);

    /// <summary>The payment types, by name.</summary>
    public Dictionary<string, long> PaymentTypes { get; } = new() { ["Money Transfer"] = 17 };

    /// <summary>The values of the code <c>Customer Identifier</c>, by name, with ids of the stand-in's own: the four of the image, and the type that <c>load</c> adds (MG6 R6).</summary>
    public Dictionary<string, long> IdentifierTypes { get; } = new(ImageIdentifierTypes) { ["IRD number"] = 31 };

    private static readonly Dictionary<string, long> ImageIdentifierTypes = new() { ["Passport"] = 1, ["Id"] = 2, ["Drivers License"] = 3, ["Any Other Id Type"] = 4 };

    public Dictionary<string, Customer> Customers { get; } = [];

    public Dictionary<string, Account> Accounts { get; } = [];

    /// <summary>A <c>total</c> the search of an account answers in place of the number of its entries.</summary>
    public Dictionary<string, int> SearchTotals { get; } = [];

    /// <summary>What the test makes of a write, or null for Fineract's own answer.</summary>
    public Func<SentRequest, Interference?> Interfere { get; set; } = _ => null;

    /// <summary>What the test makes of a read: a response of its own, or no response. Null for Fineract's own answer.</summary>
    public Func<SentRequest, Interference?> InterfereRead { get; set; } = _ => null;

    /// <summary>Called after a read was answered, so that a test can change what the stand-in holds between two reads.</summary>
    public Action<SentRequest> AfterRead { get; set; } = _ => { };

    /// <summary>The GL accounts Fineract lists, as the load left them. A test may change one.</summary>
    public JsonArray GlAccounts { get; } = JsonNode.Parse(Canned.Text("loaded/glaccounts"))!.AsArray();

    /// <summary>The journal entries of a test's own making.</summary>
    public List<JournalEntry> MadeEntries { get; } = [];

    /// <summary>The highest id of a journal entry that has its running balance: the job <c>ACC_RBAL</c> gives one to every entry made before it ran.</summary>
    public long RunningBalancesTo { get; set; }

    /// <summary>Journal entries, by id, that the job has not reached since they were made: they have no running balance.</summary>
    public HashSet<long> UncomputedEntries { get; } = [];

    /// <summary>What a test adds to the running balances of a GL account, by <c>glCode</c>.</summary>
    public Dictionary<string, decimal> RunningBalanceShifts { get; } = [];

    /// <summary>What a test makes of the rows of Fineract's report <c>Trial Balance Table</c>.</summary>
    public Action<JsonArray> TamperTrialBalance { get; set; } = _ => { };

    /// <summary>The journal entries, in the order of their ids: two for each transaction that Fineract books, and those of the test's own.</summary>
    public IEnumerable<JournalEntry> Entries => (
        from account in Accounts.Values
        let currency = Products.Single(product => product.Value == account.ProductId).Key[1..]
        from transaction in account.Transactions
        where !transaction.Reversed && !transaction.Uncounted
        let sides = transaction.Code switch
        {
            Deposit => ("1010", "2010"),
            Withdrawal => ("2010", "1010"),
            InterestPosting when transaction.Amount > 0m => ("5010", "2010"),
            WithholdTax => ("2010", "2030"),
            _ => default((string, string)?),
        }
        where sides is not null
        from entry in new[]
        {
            new JournalEntry { Id = 2 * transaction.Id, GlCode = $"{sides.Value.Item1}-{currency}", Date = transaction.Date, Debit = true, Amount = transaction.Amount },
            new JournalEntry { Id = (2 * transaction.Id) + 1, GlCode = $"{sides.Value.Item2}-{currency}", Date = transaction.Date, Debit = false, Amount = transaction.Amount },
        }
        select entry).Concat(MadeEntries).OrderBy(entry => entry.Id);

    /// <summary>Adds a journal entry of the test's own making, after every entry the stand-in holds.</summary>
    public JournalEntry AddJournalEntry(string glCode, DateOnly date, bool debit, decimal amount)
    {
        var entry = new JournalEntry { Id = 2 * _nextTransactionId++, GlCode = glCode, Date = date, Debit = debit, Amount = amount };
        MadeEntries.Add(entry);
        return entry;
    }

    /// <summary>What <c>ACC_RBAL</c> does: every journal entry made so far has its running balance.</summary>
    public void RunJob() => RunningBalancesTo = Entries.Select(entry => entry.Id).DefaultIfEmpty(0).Max();

    private JsonNode? GlAccountJson(string glCode) => GlAccounts.FirstOrDefault(account => (string?)account!["glCode"] == glCode);

    /// <summary>Asset and expense accounts add their debits; the others their credits.</summary>
    private bool DebitSide(string glCode) => (int?)GlAccountJson(glCode)?["type"]?["id"] is 1 or 5;

    private decimal Signed(JournalEntry entry) => entry.Debit == DebitSide(entry.GlCode) ? entry.Amount : -entry.Amount;

    /// <summary>The balance of the entry's GL account after it, as <c>ACC_RBAL</c> works it out: by date, and by id within a date (LG6 R43).</summary>
    private decimal RunningBalance(JournalEntry entry) =>
        Entries.Where(held => held.GlCode == entry.GlCode && (held.Date < entry.Date || (held.Date == entry.Date && held.Id <= entry.Id))).Sum(Signed) + RunningBalanceShifts.GetValueOrDefault(entry.GlCode);

    private static JsonNode Number(decimal amount) => JsonNode.Parse(amount.ToString("F6", CultureInfo.InvariantCulture))!;

    /// <summary>The most requests that were under way at once.</summary>
    public int MostInFlight { get; private set; }

    /// <summary>The requests sent, as method and path and query below the base address.</summary>
    public IReadOnlyList<string> Requests => [.. _handler.Sent.Select(sent => $"{sent.Method} {Below(sent)}")];

    /// <summary>The requests sent that are not a GET.</summary>
    public IReadOnlyList<SentRequest> Writes => [.. _handler.Sent.Where(sent => sent.Method != "GET")];

    public static string Below(SentRequest sent) => sent.PathAndQuery[ApiPath.Length..];

    /// <summary>Holds every step of these plans, as Fineract would after <c>book</c>.</summary>
    public void Holds(IEnumerable<Plan> plans)
    {
        foreach (var plan in plans)
        {
            Holds(plan, plan.Steps.Count);
        }
    }

    /// <summary>Holds the first <paramref name="steps"/> steps of a plan, as Fineract would after <c>book</c>.</summary>
    public void Holds(Plan plan, int steps)
    {
        foreach (var step in plan.Steps.Take(steps))
        {
            Holds(plan.Date, step);
        }
    }

    private void Holds(DateOnly bookedOn, Step step)
    {
        // MG6 R23: a dated step is held with its own date, booked on the date of its plan.
        var date = step.Dated ?? bookedOn;
        var amount = step.Amount is { } planned ? Decimal(planned) : 0m;
        switch (step.Kind)
        {
            case StepKind.OpenCustomer:
                var customer = step.Customer!;
                AddCustomer(new Customer
                {
                    ExternalId = customer.Number,
                    LegalForm = customer.Kind == CustomerKind.Person ? 1 : 2,
                    FirstName = customer.GivenName,
                    LastName = customer.FamilyName,
                    FullName = customer.FullName,
                    ActivationDate = date,
                });
                break;
            case StepKind.OpenAccount:
                var account = step.Account!;
                AddAccount(new Account
                {
                    ExternalId = account.Number.ToString(),
                    ClientId = Customers[account.Customer.Number].Id,
                    ProductId = Products[account.Product.ShortName],
                    Status = 300,
                    SubmittedOn = date,
                    ApprovedOn = date,
                    ActivatedOn = date,
                });
                break;
            case StepKind.TaxNumber:
                AddIdentifier(Customers[step.Customer!.Number], "IRD number", step.TaxNumber!);
                break;
            case StepKind.Deposit:
                AddTransaction(AccountOf(step), Deposit, amount, date, step.Reference).SubmittedOn = bookedOn;
                break;
            case StepKind.Withdrawal:
                AddTransaction(AccountOf(step), Withdrawal, amount, date, step.Reference).SubmittedOn = bookedOn;
                break;
            case StepKind.Hold:
                AddTransaction(AccountOf(step), OnHold, amount, date, step.Reference);
                break;
            case StepKind.Release:
                ReleaseHold(AccountOf(step), step.HoldReference!, date, step.Reference);
                break;
            case StepKind.Close or StepKind.ClosePaid:
                Close(AccountOf(step), date);
                break;
            case StepKind.ApplyAccount:
                AddAccount(new Account
                {
                    ExternalId = step.Account!.Number.ToString(),
                    ClientId = Customers[step.Account.Customer.Number].Id,
                    ProductId = Products[step.Account.Product.ShortName],
                    SubmittedOn = date,
                });
                break;
            case StepKind.Block:
                AccountOf(step).Blocked = step.Block!.Command;
                break;
            case StepKind.PostInterest:
                PostInterest(AccountOf(step), date);
                break;
            case StepKind.ChangeRate:
                Rates[step.NewRate!.Value.Product.ShortName] = step.NewRate.Value.Rate;
                break;
            case StepKind.Undo:
                AccountOf(step).Transactions.Single(transaction => transaction.ExternalId == step.Undoes!.Reference).Reversed = true;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step.Kind, "The stand-in knows no such step.");
        }
    }

    /// <summary>LG6 R23, R77: pays the balance out, if there is any, as a withdrawal with no external id, and closes the account.</summary>
    private void Close(Account account, DateOnly date)
    {
        if (account.Balance > 0m)
        {
            AddTransaction(account, Withdrawal, account.Balance, date, null);
        }

        account.Status = 600;
        account.ClosedOn = date;
    }

    /// <summary>LG6 R79: interest of the stand-in's own making and the tax on it, once for a date.</summary>
    private void PostInterest(Account account, DateOnly date)
    {
        if (!account.Transactions.Any(transaction => transaction.Code == InterestPosting && transaction.Date == date && !transaction.Reversed))
        {
            AddTransaction(account, InterestPosting, 2.00m, date, null);
            AddTransaction(account, WithholdTax, 0.35m, date, null);
        }
    }

    private Account AccountOf(Step step) => Accounts[step.Account!.Number.ToString()];

    /// <summary>A planned amount as the decimal Fineract holds.</summary>
    public static decimal Decimal(PlanAmount amount) =>
        amount.Minor / (decimal)PlanAmount.MinorUnits(amount.Currency, 1);

    public Customer AddCustomer(Customer customer)
    {
        customer.Id = _nextClientId++;
        Customers.Add(customer.ExternalId, customer);
        return customer;
    }

    public Identifier AddIdentifier(Customer customer, string type, string key)
    {
        var identifier = new Identifier { Id = _nextIdentifierId++, Type = type, Key = key };
        customer.Identifiers.Add(identifier);
        return identifier;
    }

    public Account AddAccount(Account account)
    {
        account.Id = _nextAccountId++;
        account.Rate = Rates.GetValueOrDefault(Products.FirstOrDefault(product => product.Value == account.ProductId).Key ?? string.Empty);
        Accounts.Add(account.ExternalId, account);
        return account;
    }

    public Transaction AddTransaction(Account account, string code, decimal amount, DateOnly date, string? externalId)
    {
        var transaction = new Transaction { Id = _nextTransactionId++, Code = code, Amount = amount, Date = date, ExternalId = externalId };
        account.Transactions.Add(transaction);
        account.WrittenBalance = null;
        return transaction;
    }

    private void ReleaseHold(Account account, string holdReference, DateOnly date, string? externalId)
    {
        var hold = account.Transactions.Single(transaction => transaction.ExternalId == holdReference);
        var release = AddTransaction(account, Release, hold.Amount, date, externalId);
        hold.ReleaseTransactionId = release.Id;
    }

    /// <summary>
    /// MG6 R28: what <c>psql</c> answers to one of the two statements of <c>corrupt</c>. The stand-in then serves the
    /// balance written. It takes no other text.
    /// </summary>
    public DockerResult Psql(string statement)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            statement,
            @"^UPDATE m_savings_account SET account_balance_derived = (?<cut>trunc\(account_balance_derived, (?<places>[0-9])\) \+ )?(?<value>-?[0-9]+\.[0-9]+) WHERE external_id = '(?<number>99-0001-[0-9]{7}-[0-9]{3})';$");
        if (!match.Success)
        {
            return FakeDocker.Fails($"ERROR:  the stand-in takes no statement {statement}");
        }

        if (!Accounts.TryGetValue(match.Groups["number"].Value, out var account))
        {
            return FakeDocker.Gives("UPDATE 0\n");
        }

        var value = decimal.Parse(match.Groups["value"].Value, CultureInfo.InvariantCulture);
        account.WrittenBalance = match.Groups["cut"].Success
            ? Math.Round(account.WrittenBalance ?? account.Balance, int.Parse(match.Groups["places"].Value, CultureInfo.InvariantCulture), MidpointRounding.ToZero) + value
            : value;
        return FakeDocker.Gives("UPDATE 1\n");
    }

    private bool ExternalIdInUse(string? externalId) =>
        externalId is not null && Accounts.Values.SelectMany(account => account.Transactions).Any(transaction => transaction.ExternalId == externalId);

    private HttpResponseMessage Answer(SentRequest sent)
    {
        var below = Below(sent);
        var question = below.IndexOf('?', StringComparison.Ordinal);
        var path = question < 0 ? below : below[..question];
        var query = question < 0 ? [] : below[(question + 1)..].Split('&').Select(pair => pair.Split('=', 2)).ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (sent.Method == "GET")
        {
            if (InterfereRead(sent) is { } read)
            {
                return read.Response ?? throw new HttpRequestException("The test's connection failed.");
            }

            HttpResponseMessage answer;
            lock (_gate)
            {
                answer = Read(parts, query);
            }

            AfterRead(sent);
            return answer;
        }

        if (Interfere(sent) is { } interference)
        {
            if (interference.Response is { } response)
            {
                return response;
            }

            if (interference.TakesEffect)
            {
                lock (_gate)
                {
                    Write(sent.Method, parts, query, JsonNode.Parse(sent.Body ?? "{}")!.AsObject());
                }
            }

            throw new HttpRequestException("The test's connection failed.");
        }

        lock (_gate)
        {
            return Write(sent.Method, parts, query, JsonNode.Parse(sent.Body ?? "{}")!.AsObject());
        }
    }

    private HttpResponseMessage Read(string[] parts, Dictionary<string, string> query)
    {
        if (!ReferenceLoaded && ImageReads.TryGetValue(string.Join('/', parts), out var image))
        {
            return Json(200, Canned.Text(Path.Combine("image", image)));
        }

        switch (parts)
        {
            case ["businessdate"]:
                var dates = JsonNode.Parse(Canned.Text("bank/businessdate"))!.AsArray();
                if (BusinessDate is not { } date)
                {
                    return Json(200, "[]");
                }

                dates[0]!["date"] = Date(date);
                dates[1]!["date"] = Date(date.AddDays(-1));
                return Json(200, dates.ToJsonString());
            case ["savingsproducts"]:
                var products = new JsonArray();
                foreach (var product in JsonNode.Parse(Canned.Text("loaded/savingsproducts"))!.AsArray())
                {
                    var name = (string)product!["shortName"]!;
                    if (Products.TryGetValue(name, out var id))
                    {
                        product["id"] = id;
                        product["nominalAnnualInterestRate"] = Number(Rates[name]);
                        products.Add(JsonNode.Parse(product.ToJsonString()));
                    }
                }

                return Json(200, products.ToJsonString());
            case ["savingsproducts", var productId]:
                return Products.FirstOrDefault(product => product.Value.ToString(CultureInfo.InvariantCulture) == productId).Key is { } read
                    ? Json(200, new JsonObject { ["id"] = Products[read], ["shortName"] = read, ["nominalAnnualInterestRate"] = Number(Rates[read]) }.ToJsonString())
                    : NotFound();
            case ["paymenttypes"]:
                var template = JsonNode.Parse(Canned.Text("bank/paymenttypes"))![0]!;
                var types = new JsonArray();
                foreach (var (name, id) in PaymentTypes)
                {
                    var type = JsonNode.Parse(template.ToJsonString())!;
                    type["id"] = id;
                    type["name"] = name;
                    type["description"] = name;
                    types.Add(type);
                }

                return Json(200, types.ToJsonString());
            case ["configurations", "name", "enable-business-date"]:
                var setting = JsonNode.Parse(Canned.Text("bank/configuration-enable-business-date"))!;
                setting["enabled"] = BusinessDateEnabled;
                return Json(200, setting.ToJsonString());
            case ["jobs"]:
                Jobs.ForEach(ReadRunning);
                return Json(200, new JsonArray([.. Jobs.Select(JobJson)]).ToJsonString());
            case ["jobs", "short-name", var shortName]:
                if (JobNamed(shortName) is not { } job)
                {
                    return Json(404, Canned.Text("bank/job-not-found"));
                }

                ReadRunning(job);
                return Json(200, JobJson(job).ToJsonString());
            case ["clients"]:
                var clientOffset = query.TryGetValue("offset", out var clientStart) ? int.Parse(clientStart, CultureInfo.InvariantCulture) : 0;
                var clientLimit = query.TryGetValue("limit", out var clientText) ? int.Parse(clientText, CultureInfo.InvariantCulture) : 200;
                return Json(200, new JsonObject
                {
                    ["totalFilteredRecords"] = Customers.Count,
                    ["pageItems"] = new JsonArray([.. Customers.Values.OrderBy(held => held.Id).Skip(clientOffset).Take(clientLimit).Select(held => JsonNode.Parse(CustomerJson(held)))]),
                }.ToJsonString());
            case ["savingsaccounts"]:
                var offset = int.Parse(query["offset"], CultureInfo.InvariantCulture);
                var accountLimit = int.Parse(query["limit"], CultureInfo.InvariantCulture);
                var ordered = query.GetValueOrDefault("orderBy") == "id" && query.GetValueOrDefault("sortOrder") == "ASC"
                    ? Accounts.Values.OrderBy(held => held.Id)
                    : Accounts.Values.OrderByDescending(held => held.ExternalId, StringComparer.Ordinal);
                return Json(200, new JsonObject
                {
                    ["totalFilteredRecords"] = Accounts.Count,
                    ["pageItems"] = new JsonArray([.. ordered.Skip(offset).Take(accountLimit).Select(held => JsonNode.Parse(AccountJson(held)))]),
                }.ToJsonString());
            case ["codes", "name", "Customer%20Identifier"]:
                return Json(200, Canned.Text("loaded/identifier-code"));
            case ["codes", "name", "Customer%20Identifier", "codevalues"]:
                return Json(200, new JsonArray([.. IdentifierTypes.Select((type, index) => new JsonObject
                {
                    ["id"] = type.Value,
                    ["name"] = type.Key,
                    ["position"] = index + 1,
                    ["active"] = true,
                    ["mandatory"] = false,
                })]).ToJsonString());
            case ["glaccounts"]:
                return Json(200, GlAccounts.ToJsonString());
            case ["journalentries"]:
                return JournalEntries(query);
            case ["runreports", var report]:
                return RunReport(Uri.UnescapeDataString(report), query);
            case ["clients", "external-id", var number]:
                return Customers.TryGetValue(number, out var customer) ? Json(200, CustomerJson(customer)) : NotFound();
            case ["clients", var clientId, "identifiers"]:
                if (CustomerById(clientId) is not { } identified)
                {
                    return NotFound();
                }

                return Json(200, new JsonArray([.. identified.Identifiers.Select(identifier => new JsonObject
                {
                    ["id"] = identifier.Id,
                    ["clientId"] = identified.Id,
                    ["documentType"] = new JsonObject { ["id"] = IdentifierTypes[identifier.Type], ["name"] = identifier.Type },
                    ["documentKey"] = identifier.Key,
                    ["status"] = "clientIdentifierStatusType.active",
                })]).ToJsonString());
            case ["savingsaccounts", "external-id", var number]:
                return Accounts.TryGetValue(number, out var account) ? Json(200, AccountJson(account)) : NotFound();
            case ["savingsaccounts", var accountId, "transactions", "search"]:
                var byId = Accounts.Values.SingleOrDefault(held => held.Id.ToString(CultureInfo.InvariantCulture) == accountId);
                if (byId is null)
                {
                    return NotFound();
                }

                // The offset counts pages here, as Fineract's did.
                var pageNumber = query.TryGetValue("offset", out var pageText) ? int.Parse(pageText, CultureInfo.InvariantCulture) : 0;
                var pageSize = query.TryGetValue("limit", out var sizeText) ? int.Parse(sizeText, CultureInfo.InvariantCulture) : 50;
                var inOrder = query.GetValueOrDefault("orderBy") == "id" && query.GetValueOrDefault("sortOrder") == "ASC"
                    ? byId.Transactions.OrderBy(transaction => transaction.Id)
                    : byId.Transactions.OrderByDescending(transaction => transaction.Date);
                var searchPage = JsonNode.Parse(Canned.Text("bank/search"))!;
                searchPage["total"] = byId.Transactions.Count;
                searchPage["content"] = new JsonArray([.. inOrder.Skip(pageNumber * pageSize).Take(pageSize).Select(transaction => TransactionJson(byId, transaction))]);
                return Json(200, searchPage.ToJsonString());
            case ["savingsaccounts", "external-id", var owner, "transactions", "external-id", var reference]:
                return Accounts.TryGetValue(owner, out var owning) && owning.Transactions.SingleOrDefault(transaction => transaction.ExternalId == reference) is { } single
                    ? Json(200, TransactionJson(owning, single).ToJsonString())
                    : NotFound();
            case ["savingsaccounts", "external-id", var number, "transactions", "search"]:
                if (!Accounts.TryGetValue(number, out var searched))
                {
                    return NotFound();
                }

                var from = DateOnly.ParseExact(query["fromDate"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var to = DateOnly.ParseExact(query["toDate"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var limit = query.TryGetValue("limit", out var text) ? int.Parse(text, CultureInfo.InvariantCulture) : 50;
                var found = searched.Transactions.Where(transaction => transaction.Date >= from && transaction.Date <= to).ToArray();
                var page = JsonNode.Parse(Canned.Text("bank/search"))!;
                page["total"] = SearchTotals.TryGetValue(number, out var total) ? total : found.Length;
                page["content"] = new JsonArray([.. found.Take(limit).Select(transaction => TransactionJson(searched, transaction))]);
                return Json(200, page.ToJsonString());
            default:
                return CannedHandler.CannedResponse(404, "other-shape-404");
        }
    }

    private Customer? CustomerById(string id) => Customers.Values.SingleOrDefault(held => held.Id.ToString(CultureInfo.InvariantCulture) == id);

    /// <summary>LG6 R73: one identifier of a type for a customer, and no two customers with the same key of a type.</summary>
    private HttpResponseMessage Identify(Customer customer, JsonObject body)
    {
        var type = IdentifierTypes.Single(type => type.Value == (long)body["documentTypeId"]!).Key;
        var key = (string)body["documentKey"]!;
        if ((string?)body["status"] != "Active")
        {
            return CannedHandler.CannedResponse(500, "other-shape-404");
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            return Refusal(400, "validation.msg.validation.errors.exist", "validation.msg.clientIdentifier.documentKey.cannot.be.blank");
        }

        if (key.Length > 50)
        {
            return Refusal(403, "error.msg.clientIdentifier.unknown.data.integrity.issue");
        }

        if (customer.Identifiers.Any(held => held.Type == type))
        {
            return Refusal(403, "validation.msg.domain.rule.violation", "error.msg.clientIdentifier.type.duplicate");
        }

        if (Customers.Values.SelectMany(held => held.Identifiers).Any(held => held.Type == type && held.Key == key))
        {
            return Refusal(403, "validation.msg.domain.rule.violation", "error.msg.clientIdentifier.identityKey.duplicate");
        }

        var identifier = AddIdentifier(customer, type, key);
        return Json(200, $$"""{"officeId":1,"clientId":{{customer.Id}},"resourceId":{{identifier.Id}}}""");
    }

    /// <summary><c>GET /journalentries</c>, by GL account and dates, in the order of their ids, with their running balances when asked.</summary>
    private HttpResponseMessage JournalEntries(Dictionary<string, string> query)
    {
        var found = Entries;
        if (query.TryGetValue("glAccountId", out var glAccountId))
        {
            var code = (string?)GlAccounts.FirstOrDefault(account => ((long?)account!["id"])?.ToString(CultureInfo.InvariantCulture) == glAccountId)?["glCode"];
            found = found.Where(entry => entry.GlCode == code);
        }

        if (query.TryGetValue("fromDate", out var from))
        {
            found = found.Where(entry => entry.Date >= DateOnly.ParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        if (query.TryGetValue("toDate", out var to))
        {
            found = found.Where(entry => entry.Date <= DateOnly.ParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        // LG6 R81: by entry_date, the entries of one date are in no order of their ids; here the lowest comes first.
        if (query.GetValueOrDefault("orderBy") is { } order && order is not ("id" or "entry_date"))
        {
            return CannedHandler.CannedResponse(500, "other-shape-404");
        }

        var descending = query.GetValueOrDefault("sortOrder") == "DESC";
        var all = (query.GetValueOrDefault("orderBy") == "entry_date"
            ? descending ? found.OrderByDescending(entry => entry.Date) : found.OrderBy(entry => entry.Date)
            : descending ? found.OrderByDescending(entry => entry.Id) : found).ToList();
        var offset = query.TryGetValue("offset", out var start) ? int.Parse(start, CultureInfo.InvariantCulture) : 0;
        var limit = query.TryGetValue("limit", out var size) ? int.Parse(size, CultureInfo.InvariantCulture) : 200;
        var running = query.GetValueOrDefault("runningBalance") == "true";
        var items = new JsonArray();
        foreach (var entry in all.Skip(offset).Take(limit))
        {
            var computed = entry.Id <= RunningBalancesTo && !UncomputedEntries.Contains(entry.Id);
            items.Add(new JsonObject
            {
                ["id"] = entry.Id,
                ["officeId"] = 1,
                ["glAccountId"] = (long?)GlAccountJson(entry.GlCode)?["id"],
                ["glAccountCode"] = entry.GlCode,
                ["transactionDate"] = Date(entry.Date),
                ["entryType"] = new JsonObject
                {
                    ["id"] = entry.Debit ? 2 : 1,
                    ["code"] = entry.Debit ? "journalEntryType.debit" : "journalEntryType.credit",
                    ["value"] = entry.Debit ? "DEBIT" : "CREDIT",
                },
                ["amount"] = Number(entry.Amount),
                ["currency"] = new JsonObject { ["code"] = entry.GlCode[^3..], ["decimalPlaces"] = 2 },
                ["officeRunningBalance"] = running ? Number(computed ? RunningBalance(entry) : 0m) : null,
                ["organizationRunningBalance"] = running ? Number(computed ? RunningBalance(entry) : 0m) : null,
                ["runningBalanceComputed"] = running ? computed : null,
            });
        }

        return Json(200, new JsonObject { ["totalFilteredRecords"] = all.Count, ["pageItems"] = items }.ToJsonString());
    }

    /// <summary>
    /// Fineract's report <c>Trial Balance Table</c>: for each GL account with an entry between the two dates, in the
    /// order of their <c>glcode</c>, its debits less its credits under <c>debit</c> for an asset and an expense, and its
    /// credits less its debits under <c>credit</c> for the others.
    /// </summary>
    private HttpResponseMessage RunReport(string report, Dictionary<string, string> query)
    {
        if (report != "Trial Balance Table")
        {
            return Refusal(404, "error.msg.resource.not.found", "error.msg.report.name.not.found");
        }

        if (!query.TryGetValue("R_startDate", out var startText) || !query.TryGetValue("R_endDate", out var endText))
        {
            return Refusal(400, "validation.msg.validation.errors.exist", "error.msg.report.missing.parameter");
        }

        var start = DateOnly.ParseExact(startText, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var end = DateOnly.ParseExact(endText, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var rows = new JsonArray();
        foreach (var account in Entries.Where(entry => entry.Date >= start && entry.Date <= end).GroupBy(entry => entry.GlCode).OrderBy(account => account.Key, StringComparer.Ordinal))
        {
            var debitSide = DebitSide(account.Key);
            var figure = account.Sum(Signed);
            rows.Add(new JsonObject
            {
                ["glcode"] = account.Key,
                ["name"] = (string?)GlAccountJson(account.Key)?["name"],
                ["debit"] = debitSide ? Number(figure) : null,
                ["credit"] = debitSide ? null : Number(figure),
            });
        }

        TamperTrialBalance(rows);
        return Json(200, rows.ToJsonString());
    }

    private HttpResponseMessage Write(string method, string[] parts, Dictionary<string, string> query, JsonObject body)
    {
        query.TryGetValue("command", out var command);
        if (!ReferenceLoaded && LoadWrite(method, parts, body) is { } loaded)
        {
            return loaded;
        }

        switch (parts)
        {
            case ["jobs", "short-name", var shortName] when command == "executeJob":
                if (JobNamed(shortName) is not { } started)
                {
                    return Json(404, Canned.Text("bank/job-not-found"));
                }

                started.Started++;
                started.Running = true;
                started.RemainingReads = RunningReads;
                return CannedHandler.Response(202, []);
            case ["jobs", "short-name", var shortName] when method == "PUT":
                if (JobNamed(shortName) is not { } switched)
                {
                    return Json(404, Canned.Text("bank/job-not-found"));
                }

                var changed = switched.Active != (bool)body["active"]!;
                switched.Active = (bool)body["active"]!;
                var put = new JsonObject { ["resourceId"] = switched.Id };
                if (changed)
                {
                    put["changes"] = new JsonObject { ["active"] = switched.Active };
                }

                return Json(200, put.ToJsonString());
            case ["businessdate"]:
                var asked = BodyDate(body, "date");
                DateWrites.Add(new DateWrite(BusinessDate, (string)body["type"]!, asked));
                var before = BusinessDate;
                BusinessDate = asked;
                var answer = new JsonObject { ["description"] = "Business Date", ["type"] = "BUSINESS_DATE", ["date"] = Date(asked) };
                if (before != asked)
                {
                    answer["changes"] = new JsonObject { ["COB_DATE"] = Date(asked.AddDays(-1)), ["BUSINESS_DATE"] = Date(asked) };
                }

                return Json(200, answer.ToJsonString());
            case ["codes", "1", "codevalues"]:
                var typeName = (string)body["name"]!;
                if (!IdentifierTypes.TryAdd(typeName, 31))
                {
                    return Refusal(403, "error.msg.code.value.duplicate.label");
                }

                return Json(200, """{"resourceId":1,"subResourceId":31}""");
            case ["clients"]:
                var externalId = (string)body["externalId"]!;
                if (Customers.ContainsKey(externalId))
                {
                    return Refusal(403, "error.msg.client.duplicate.externalId");
                }

                if (BodyDate(body, "activationDate") > BusinessDate)
                {
                    return Refusal(400, "validation.msg.validation.errors.exist", "validation.msg.client.activationDate.is.after.business.date");
                }

                var customer = AddCustomer(new Customer
                {
                    ExternalId = externalId,
                    LegalForm = (int)body["legalFormId"]!,
                    FirstName = (string?)body["firstname"],
                    LastName = (string?)body["lastname"],
                    FullName = (string?)body["fullname"],
                    Active = (bool)body["active"]!,
                    ActivationDate = BodyDate(body, "activationDate"),
                    OfficeId = (long)body["officeId"]!,
                });
                return Json(200, $$"""{"officeId":1,"clientId":{{customer.Id}},"resourceId":{{customer.Id}},"resourceExternalId":"{{externalId}}"}""");
            case ["savingsproducts", var productId] when method == "PUT":
                if (Products.FirstOrDefault(product => product.Value.ToString(CultureInfo.InvariantCulture) == productId).Key is not { } changing)
                {
                    return NotFound();
                }

                Rates[changing] = body["nominalAnnualInterestRate"]!.GetValue<decimal>();
                return Json(200, new JsonObject { ["resourceId"] = Products[changing], ["changes"] = body.DeepClone() }.ToJsonString());
            case ["clients", var identifiedId, "identifiers"]:
                return CustomerById(identifiedId) is { } identified ? Identify(identified, body) : NotFound();
            case ["savingsaccounts"]:
                var number = (string)body["externalId"]!;
                if (Accounts.ContainsKey(number))
                {
                    return Refusal(403, "error.msg.savingsaccount.unknown.data.integrity.issue");
                }

                var clientId = (long)body["clientId"]!;
                if (Customers.Values.All(held => held.Id != clientId))
                {
                    return Refusal(404, "error.msg.client.id.invalid");
                }

                var account = AddAccount(new Account
                {
                    ExternalId = number,
                    ClientId = clientId,
                    ProductId = (long)body["productId"]!,
                    SubmittedOn = BodyDate(body, "submittedOnDate"),
                });
                return Json(200, $$"""{"officeId":1,"clientId":{{clientId}},"savingsId":{{account.Id}},"resourceId":{{account.Id}},"gsimId":0}""");
            case ["savingsaccounts", "external-id", var held]:
                if (!Accounts.TryGetValue(held, out var commanded))
                {
                    return NotFound();
                }

                switch (command)
                {
                    case "approve" when commanded.Status == 100:
                        commanded.Status = 200;
                        commanded.ApprovedOn = BodyDate(body, "approvedOnDate");
                        break;
                    case "approve":
                        return Refusal(400, "validation.msg.validation.errors.exist", "validation.msg.savingsaccount.approval.not.in.submittedandpendingapproval.state");
                    case "activate" when commanded.Status == 200:
                        commanded.Status = 300;
                        commanded.ActivatedOn = BodyDate(body, "activatedOnDate");
                        break;
                    case "activate":
                        return Refusal(400, "validation.msg.validation.errors.exist", "validation.msg.savingsaccount.activate.not.in.approved.state");
                    case "close" when commanded.Status == 300 && commanded.Blocked is not null:
                        return Refusal(400, "validation.msg.validation.errors.exist", "validation.msg.savingsaccount.account.is.in.blocked.state");
                    case "close" when commanded.Status == 300 && commanded.OnHoldAmount != 0m:
                        return Refusal(400, "validation.msg.validation.errors.exist", "validation.msg.savingsaccount.amount.is.on.hold.release.the.amount.to.continue");
                    case "close" when commanded.Status == 300 && (commanded.Balance == 0 || (bool?)body["withdrawBalance"] == true):
                        if (commanded.Balance != 0m && body["paymentTypeId"] is null)
                        {
                            return Refusal(400, "validation.msg.validation.errors.exist", "validation.msg.paymentTypeId.cannot.be.blank");
                        }

                        Close(commanded, BodyDate(body, "closedOnDate"));
                        break;
                    case "block" or "blockDebit" or "blockCredit" when commanded.Status == 300 && body["reasonForBlock"] is not null:
                        commanded.Blocked = command;
                        break;
                    case "postInterest" when commanded.Status is 300 or 600:
                        if (BusinessDate is { Day: 1 } first)
                        {
                            PostInterest(commanded, first);
                        }

                        break;
                    case "close" when commanded.Status == 300:
                        return Refusal(403, "validation.msg.domain.rule.violation", "validation.msg.savingsaccount.close.results.in.balance.not.zero");
                    default:
                        return Refusal(400, "validation.msg.validation.errors.exist", "validation.msg.savingsaccount.not.in.state");
                }

                return Json(200, new JsonObject
                {
                    ["officeId"] = 1,
                    ["clientId"] = commanded.ClientId,
                    ["savingsId"] = commanded.Id,
                    ["resourceId"] = commanded.Id,
                    ["changes"] = new JsonObject { ["status"] = new JsonObject { ["id"] = commanded.Status } },
                }.ToJsonString());
            case ["savingsaccounts", var id] when command == "postInterest":
                var posted = Accounts.Values.SingleOrDefault(held => held.Id.ToString(CultureInfo.InvariantCulture) == id);
                if (posted is null)
                {
                    return NotFound();
                }

                InterestRequests[posted.Id] = InterestRequests.GetValueOrDefault(posted.Id) + 1;
                posted.WrittenBalance = null;
                if (BusinessDate is { Day: 1 } due && posted.Status == 300 && posted.ActivatedOn < due)
                {
                    InterestPostings.Add((posted.Id, due));
                }

                return Json(200, $$"""{"officeId":1,"clientId":{{posted.ClientId}},"savingsId":{{posted.Id}},"resourceId":{{posted.Id}}}""");
            case ["savingsaccounts", var id] when command == "calculateInterest":
                if (Accounts.Values.SingleOrDefault(held => held.Id.ToString(CultureInfo.InvariantCulture) == id) is not { } calculated)
                {
                    return NotFound();
                }

                CalculateInterest(calculated);
                return Json(200, $$"""{"officeId":1,"clientId":{{calculated.ClientId}},"savingsId":{{calculated.Id}},"resourceId":{{calculated.Id}}}""");
            case ["savingsaccounts", "external-id", var held, "transactions"]:
                return Transact(held, command, body);
            case ["savingsaccounts", "external-id", var held, "transactions", "external-id", var undone] when command == "undo":
                return Accounts.TryGetValue(held, out var rewritten) && rewritten.Transactions.SingleOrDefault(transaction => transaction.ExternalId == undone) is { } undoing
                    ? Undo(rewritten, undoing)
                    : NotFound();
            case ["savingsaccounts", "external-id", var held, "transactions", "external-id", var hold] when command == "releaseAmount":
                if (!Accounts.TryGetValue(held, out var released))
                {
                    return NotFound();
                }

                var holding = released.Transactions.SingleOrDefault(transaction => transaction.ExternalId == hold);
                if (holding is null)
                {
                    return NotFound();
                }

                if (holding.ReleaseTransactionId != 0)
                {
                    return Refusal(403, "validation.msg.domain.rule.violation", "error.msg.saving.account.amount.is.already.released");
                }

                if (ExternalIdInUse((string?)body["externalId"]))
                {
                    return Refusal(403, "error.msg.data.integrity.issue");
                }

                ReleaseHold(released, hold, BodyDate(body, "transactionDate"), (string?)body["externalId"]);
                return Json(200, $$"""{"officeId":1,"clientId":{{released.ClientId}},"savingsId":{{released.Id}},"resourceId":{{released.Transactions[^1].Id}}}""");
            default:
                return CannedHandler.CannedResponse(404, "other-shape-404");
        }
    }

    /// <summary>The writes of a load of the image (LG2 R14), on a stand-in that was emptied.</summary>
    private HttpResponseMessage? LoadWrite(string method, string[] parts, JsonObject body)
    {
        switch (method, string.Join('/', parts))
        {
            case ("PUT", "configurations/name/enable-business-date"):
                BusinessDateEnabled = (bool)body["enabled"]!;
                return Json(200, """{"resourceId":44,"changes":{"enabled":true}}""");
            case ("PUT", "currencies"):
                return Json(200, """{"currencies":["NZD","USD"],"changes":{"currencies":["NZD","USD"]}}""");
            case ("POST", "glaccounts" or "taxes/component" or "taxes/group"):
                return Json(200, $$"""{"resourceId":{{_nextResourceId++}}}""");
            case ("POST", "savingsproducts"):
                var id = 41 + Products.Count;
                Products[(string)body["shortName"]!] = id;
                if (Products.Count == ReferenceData.Products.Count)
                {
                    ReferenceLoaded = true;
                }

                return Json(200, $$"""{"resourceId":{{id}}}""");
            default:
                return null;
        }
    }

    private HttpResponseMessage Transact(string number, string? command, JsonObject body)
    {
        if (!Accounts.TryGetValue(number, out var account))
        {
            return NotFound();
        }

        if (account.Status != 300)
        {
            return Refusal(403, "validation.msg.domain.rule.violation", "error.msg.savingsaccount.transaction.account.is.not.active");
        }

        var externalId = (string?)body["externalId"];
        var amount = body["transactionAmount"]!.GetValue<decimal>();
        var date = BodyDate(body, "transactionDate");
        if (date > BusinessDate)
        {
            return Refusal(400, "validation.msg.validation.errors.exist", "validation.msg.savingsaccount.transaction.in.the.future");
        }

        if (command is "deposit" or "withdrawal" && body["paymentTypeId"] is null)
        {
            return Refusal(400, "validation.msg.validation.errors.exist", "validation.msg.paymentTypeId.cannot.be.blank");
        }

        if (command == "holdAmount" && body["reasonForBlock"] is null)
        {
            return Refusal(400, "validation.msg.validation.errors.exist", "validation.msg.reasonForBlock.cannot.be.blank");
        }

        if (command == "withdrawal" && (amount > account.Balance - account.OnHoldAmount || !Covers(account, date, amount)))
        {
            return Refusal(403, "validation.msg.domain.rule.violation", "error.msg.savingsaccount.transaction.insufficient.account.balance");
        }

        var blocked = (account.Blocked, command) switch
        {
            ("block", "deposit" or "withdrawal") => "error.msg.saving.account.blocked.transaction.not.allowed",
            ("blockDebit", "withdrawal") => "error.msg.savings.account.debit.transaction.not.allowed",
            ("blockCredit", "deposit") => "error.msg.savings.account.credit.transaction.not.allowed",
            _ => null,
        };
        if (blocked is not null)
        {
            return Refusal(403, "validation.msg.domain.rule.violation", blocked);
        }

        if (ExternalIdInUse(externalId))
        {
            return Refusal(403, "error.msg.data.integrity.issue");
        }

        var code = command switch
        {
            "deposit" => Deposit,
            "withdrawal" => Withdrawal,
            "holdAmount" => OnHold,
            _ => null,
        };
        if (code is null)
        {
            return CannedHandler.CannedResponse(404, "other-shape-404");
        }

        var transaction = AddTransaction(account, code, amount, date, externalId);
        transaction.SubmittedOn = BusinessDate;
        return Json(200, code == OnHold
            ? $$"""{"officeId":1,"clientId":{{account.ClientId}},"savingsId":{{account.Id}},"resourceId":{{transaction.Id}}}"""
            : $$$"""{"officeId":1,"clientId":{{{account.ClientId}}},"savingsId":{{{account.Id}}},"resourceId":{{{transaction.Id}}},"changes":{"paymentTypeId":{{{body["paymentTypeId"]}}}}}""");
    }

    /// <summary>The balance of an account after each of its transactions that moves money, in the order of their dates.</summary>
    private static IEnumerable<(DateOnly Date, decimal Balance)> Standing(Account account)
    {
        var balance = 0m;
        foreach (var transaction in account.Transactions.Where(MovesMoney).OrderBy(transaction => transaction.Date).ThenBy(transaction => transaction.Id))
        {
            balance += DebitKinds.Contains(transaction.Code) ? -transaction.Amount : transaction.Amount;
            yield return (transaction.Date, balance);
        }
    }

    /// <summary>LG6 R36: whether a withdrawal of a date leaves no balance below zero: the one that stood at the end of that date, and each after it.</summary>
    private static bool Covers(Account account, DateOnly date, decimal amount)
    {
        var standing = Standing(account).ToList();
        return standing.Where(after => after.Date > date).Append(standing.LastOrDefault(until => until.Date <= date)).All(stood => stood.Balance >= amount);
    }

    /// <summary>LG6 R33, R36: marks a transaction as undone in place, unless the balance would then go below zero at a later one.</summary>
    private static HttpResponseMessage Undo(Account account, Transaction transaction)
    {
        var before = transaction.Reversed;
        transaction.Reversed = true;
        if (Standing(account).Any(standing => standing.Balance < 0m))
        {
            transaction.Reversed = before;
            return Refusal(400, "validation.msg.validation.errors.exist", "validation.msg.savingsaccount.undotransaction.results.in.balance.going.negative");
        }

        return Json(200, $$"""{"officeId":1,"clientId":{{account.ClientId}},"savingsId":{{account.Id}},"resourceId":{{account.Id}}}""");
    }

    private static DateOnly BodyDate(JsonObject body, string name) =>
        DateOnly.ParseExact((string)body[name]!, (string)body["dateFormat"]!, CultureInfo.InvariantCulture);

    private static JsonArray Date(DateOnly date) => [date.Year, date.Month, date.Day];

    private static string CustomerJson(Customer customer)
    {
        var json = JsonNode.Parse(Canned.Text("bank/client"))!.AsObject();
        json["id"] = customer.Id;
        json["accountNo"] = customer.Id.ToString("D9", CultureInfo.InvariantCulture);
        json["externalId"] = customer.ExternalId;
        if (!customer.HasExternalId)
        {
            json.Remove("externalId");
        }

        json["active"] = customer.Active;
        json["status"] = new JsonObject
        {
            ["id"] = customer.Active ? 300 : 100,
            ["code"] = customer.Active ? "clientStatusType.active" : "clientStatusType.pending",
            ["value"] = customer.Active ? "Active" : "Pending",
        };
        json["activationDate"] = Date(customer.ActivationDate);
        json["officeId"] = customer.OfficeId;
        if (customer.LegalForm == 0)
        {
            json.Remove("legalForm");
        }
        else
        {
            json["legalForm"]!["id"] = customer.LegalForm;
            json["legalForm"]!["code"] = customer.LegalForm == 1 ? "legalFormType.person" : "legalFormType.entity";
            json["legalForm"]!["value"] = customer.LegalForm == 1 ? "Person" : "Entity";
        }

        var customerTimeline = new JsonObject { ["submittedOnDate"] = Date(customer.ActivationDate) };
        if (customer.Active)
        {
            customerTimeline["activatedOnDate"] = Date(customer.ActivationDate);
        }

        json["timeline"] = customerTimeline;
        json.Remove("firstname");
        json.Remove("lastname");
        if (customer.FullName is { } full)
        {
            json["fullname"] = full;
            json["displayName"] = full;
        }
        else
        {
            json["firstname"] = customer.FirstName;
            json["lastname"] = customer.LastName;
            json["displayName"] = $"{customer.FirstName} {customer.LastName}";
        }

        return json.ToJsonString();
    }

    private string AccountJson(Account account)
    {
        var json = JsonNode.Parse(Canned.Text("bank/savingsaccount"))!.AsObject();
        var shortName = Products.Single(product => product.Value == account.ProductId).Key;
        var currency = shortName[1..];
        json["id"] = account.Id;
        json["accountNo"] = account.Id.ToString("D9", CultureInfo.InvariantCulture);
        json["externalId"] = account.ExternalId;
        if (!account.HasExternalId)
        {
            json.Remove("externalId");
        }

        json["clientId"] = account.ClientId;
        json["savingsProductId"] = account.ProductId;
        json["nominalAnnualInterestRate"] = Number(account.Rate);
        json["savingsProductName"] = ReferenceData.Products.Single(product => product.ShortName == shortName).Name;
        json["status"] = new JsonObject
        {
            ["id"] = account.Status,
            ["code"] = account.Status switch
            {
                100 => "savingsAccountStatusType.submitted.and.pending.approval",
                200 => "savingsAccountStatusType.approved",
                300 => "savingsAccountStatusType.active",
                _ => "savingsAccountStatusType.closed",
            },
            ["active"] = account.Status == 300,
            ["closed"] = account.Status == 600,
        };
        json["subStatus"] = new JsonObject
        {
            ["id"] = account.Blocked switch { "block" => 400, "blockCredit" => 500, "blockDebit" => 600, _ => 0 },
            ["code"] = $"SavingsAccountSubStatusEnum.{account.Blocked ?? "none"}",
            ["value"] = account.Blocked switch { "block" => "Block", "blockCredit" => "BlockCredit", "blockDebit" => "BlockDebit", _ => "None" },
            ["none"] = account.Blocked is null,
            ["inactive"] = false,
            ["dormant"] = false,
            ["escheat"] = false,
            ["block"] = account.Blocked == "block",
            ["blockCredit"] = account.Blocked == "blockCredit",
            ["blockDebit"] = account.Blocked == "blockDebit",
        };
        var timeline = new JsonObject { ["submittedOnDate"] = Date(account.SubmittedOn) };
        if (account.ApprovedOn is { } approved)
        {
            timeline["approvedOnDate"] = Date(approved);
        }

        if (account.ActivatedOn is { } activated)
        {
            timeline["activatedOnDate"] = Date(activated);
        }

        if (account.ClosedOn is { } closed)
        {
            timeline["closedOnDate"] = Date(closed);
        }

        json["timeline"] = timeline;
        json["currency"]!["code"] = currency;
        var summary = new JsonObject();
        var deposits = account.Transactions.Where(transaction => MovesMoney(transaction) && transaction.Code == Deposit).ToList();
        if (deposits.Count > 0)
        {
            summary["totalDeposits"] = deposits.Sum(transaction => transaction.Amount);
            summary["totalWithdrawals"] = account.Transactions.Where(transaction => MovesMoney(transaction) && transaction.Code == Withdrawal).Sum(transaction => transaction.Amount);
        }

        var balance = (account.WrittenBalance ?? account.Balance) + account.BalanceShift;
        summary["accountBalance"] = balance;
        summary["availableBalance"] = balance - account.OnHoldAmount;
        summary["interestNotPosted"] = account.InterestNotPosted;
        if (account.InterestAsAt is { } interestAsAt)
        {
            summary["lastInterestCalculationDate"] = Date(interestAsAt);
        }

        json["summary"] = summary;
        json["savingsAmountOnHold"] = JsonNode.Parse(account.OnHoldAmount.ToString("F6", CultureInfo.InvariantCulture));
        return json.ToJsonString();
    }

    private static JsonNode TransactionJson(Account account, Transaction transaction)
    {
        var json = JsonNode.Parse(Canned.Text("bank/transaction"))!.AsObject();
        json["id"] = transaction.Id;
        json["transactionType"] = new JsonObject
        {
            ["id"] = transaction.Code switch { Deposit => 1, Withdrawal => 2, InterestPosting => 3, WithholdTax => 19, OnHold => 20, Release => 21, _ => 99 },
            ["code"] = transaction.Code,
            ["value"] = transaction.Code[(transaction.Code.IndexOf('.', StringComparison.Ordinal) + 1)..],
        };
        json["entryType"] = DebitKinds.Contains(transaction.Code) ? "DEBIT" : "CREDIT";
        json["accountId"] = account.Id;
        json["externalId"] = transaction.ExternalId;
        json["date"] = Date(transaction.Date);
        json["submittedOnDate"] = Date(transaction.SubmittedOn ?? transaction.Date);
        json["amount"] = JsonNode.Parse(transaction.Amount.ToString("F6", CultureInfo.InvariantCulture));
        json["reversed"] = transaction.Reversed;
        json["releaseTransactionId"] = transaction.ReleaseTransactionId;
        return json;
    }

    public static HttpResponseMessage Json(int status, string body) =>
        CannedHandler.Response(status, System.Text.Encoding.UTF8.GetBytes(body));

    public static HttpResponseMessage NotFound() => CannedHandler.CannedResponse(404, "resource-not-found");

    /// <summary>A refusal in Fineract's shape, with its error code and, when given, one entry.</summary>
    public static HttpResponseMessage Refusal(int status, string code, string? entry = null)
    {
        var errors = new JsonArray();
        if (entry is not null)
        {
            errors.Add(new JsonObject
            {
                ["developerMessage"] = "Made up for a test.",
                ["defaultUserMessage"] = "Made up for a test.",
                ["userMessageGlobalisationCode"] = entry,
                ["parameterName"] = "id",
            });
        }

        return Json(status, new JsonObject
        {
            ["developerMessage"] = "Made up for a test.",
            ["httpStatusCode"] = status.ToString(CultureInfo.InvariantCulture),
            ["defaultUserMessage"] = "Made up for a test.",
            ["userMessageGlobalisationCode"] = code,
            ["errors"] = errors,
        }.ToJsonString());
    }
}
