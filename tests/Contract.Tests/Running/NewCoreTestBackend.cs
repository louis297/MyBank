using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Testing;

namespace MyBank.Contract.Tests;

/// <summary>
/// The test backend for the new core (MG1 R28 to R31), which is in the hosts of the bank under test themselves. It makes its bank, and does what a test asks,
/// through the operator routes of the core. Its two hooks alone reach the database, as the core's module login, since no route brings the core into those states.
/// It is made in a second way for a bank that goes on with it (CO2 R30): then it takes accounts on, as the core's module login too, since no route takes one on.
/// No other file of this project names the new core.
/// </summary>
internal sealed partial class NewCoreTestBackend : ITestBackend
{
    /// <summary>The states that not every backend has. The new core has this one.</summary>
    public const BackendStates States = BackendStates.DateIsClosing;

    /// <summary>The first business date. No test moves the date on as far as the first of the next month, whose close pays every account its interest.</summary>
    private static readonly DateOnly First = new(2026, 12, 1);

    /// <summary>How many business dates are closed before the first test: a movement may be dated on each of them.</summary>
    private const int DaysBefore = 3;

    /// <summary>How many accounts are kept for the tests that book into the past. Each goes to one test.</summary>
    private const int OldAccounts = 4;

    /// <summary>How long a close may take, of one business date or of a few: longer than any takes on a busy machine.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

    private readonly TestDatabase _database;
    private readonly DateOnly _first;

    /// <summary>The accounts that it takes on, or null when it makes a bank of its own.</summary>
    private readonly IReadOnlyList<AccountThatGoesOn>? _goingOn;
    private readonly ConcurrentQueue<string> _oldAccounts = new();
    private HttpClient? _operator;
    private bool _isMade;
    private string? _customer;
    private string? _accountOfTheHook;
    private SqlConnection? _held;

    private NewCoreTestBackend(TestDatabase database, DateOnly first, IReadOnlyList<AccountThatGoesOn>? goingOn) => (_database, _first, _goingOn) = (database, first, goingOn);

    /// <param name="database">The database of the bank under test.</param>
    public static Task<ITestBackend> Start(TestDatabase database) => Task.FromResult<ITestBackend>(new NewCoreTestBackend(database, First, goingOn: null));

    /// <summary>
    /// The test backend for a bank that goes on with it (CO2 R30): with the first business date that it is given, its chart and its products, and the accounts that it
    /// takes on. It closes no date and has no account of its own, and so it cannot stop taking bookings.
    /// </summary>
    /// <param name="database">The database of the bank under test.</param>
    /// <param name="first">The first business date.</param>
    /// <param name="accounts">The accounts that it takes on.</param>
    public static (ITestBackend Backend, IReadOnlyList<ITestAccount> Accounts) GoOn(TestDatabase database, DateOnly first, IReadOnlyList<AccountThatGoesOn> accounts)
    {
        var backend = new NewCoreTestBackend(database, first, accounts);
        return (backend, [.. accounts.Select(account => new Account(backend, account.Number, account.Currency))]);
    }

    public IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
    {
        ["Backend__Name"] = "newcore",
        ["NewCore__SettlementAccounts__NZD"] = SettlementAccount("NZD"),
        ["NewCore__SettlementAccounts__USD"] = SettlementAccount("USD"),
        ["Core__Eod__Interval"] = "00:00:01",
    };

    /// <summary>Makes the bank when it hears of bank-api for the first time (R29). bank-worker, which closes the dates, may start meanwhile.</summary>
    public async Task BankApiIsAlive(HttpClient operatorRoutes)
    {
        _operator = operatorRoutes;
        if (_isMade)
        {
            return;
        }

        await Do("first-business-date", new { firstBusinessDate = Text(_first), calendarMode = "fastForward" }, "set");
        foreach (var currency in new[] { "NZD", "USD" })
        {
            await Do("ledger-currencies", new { currency }, "kept");
            foreach (var (number, name, glAccountType, hasSubledger) in new[]
            {
                (SettlementAccount(currency), "Settlement", "asset", false), ($"2010-{currency}", "Customer deposits", "liability", true),
                ($"5010-{currency}", "Interest expense", "expense", false), ($"2020-{currency}", "Interest payable", "liability", false),
                ($"2030-{currency}", "Withholding tax payable", "liability", false),
            })
            {
                await Do("gl-accounts", new { glAccountNumber = number, name = $"{name} ({currency})", glAccountType, currency, hasSubledger }, "opened");
            }

            await Do(
                "products",
                new { productCode = Product(currency, paysInterest: false), name = $"Plain ({currency})", currency, glAccountNumber = $"2010-{currency}", paysInterest = false },
                "opened");
            await Do(
                "products",
                new
                {
                    productCode = Product(currency, paysInterest: true),
                    name = $"With interest ({currency})",
                    currency,
                    glAccountNumber = $"2010-{currency}",
                    paysInterest = true,
                    interestExpenseGlAccountNumber = $"5010-{currency}",
                    interestPayableGlAccountNumber = $"2020-{currency}",
                    taxPayableGlAccountNumber = $"2030-{currency}",
                    dayCount = "actual365",

                    // 1,000.00 earns 1.00 a day.
                    tiers = new[] { new { fromAmount = Money(0m, currency), annualRate = "36.5" } },
                },
                "opened");
        }

        if (_goingOn is null)
        {
            await OpenItsOwn();
        }
        else
        {
            await TakeOn(_goingOn);
        }

        _isMade = true;
    }

    /// <summary>Opens the customer and the accounts of a bank that begins with this backend, and closes the dates before the first test.</summary>
    private async Task OpenItsOwn()
    {
        // It has given no tax data, so tax is withheld from its interest at the highest rate.
        var customer = await Do("customers", new { requestId = NewId(), customerKind = "person", name = "Aroha Ngata" }, "opened");
        _customer = customer.GetProperty("customerNumber").GetString()!;
        for (var n = 0; n < OldAccounts; n++)
        {
            _oldAccounts.Enqueue(await Open("NZD", paysInterest: false));
        }

        // The close of a date writes the accrued interest of this account, which the hook holds.
        _accountOfTheHook = await Open("NZD", paysInterest: true);
        await new Account(this, _accountOfTheHook, "NZD").Credit(1000m);
        await SetBusinessDate(_first.AddDays(DaysBefore));
    }

    /// <summary>Takes the accounts on, as at the day before the business date, each under its number and with its balance, for one customer (MG3).</summary>
    private async Task TakeOn(IReadOnlyList<AccountThatGoesOn> accounts)
    {
        var customer = await _database.TakeOnCustomer("C000001");
        var asAt = Primitives.BusinessDate.FromDateOnly(_first.AddDays(-1));
        foreach (var account in accounts)
        {
            await _database.TakeOnAccount(new AccountToTakeOn
            {
                Number = AccountNumber.Of(account.Number),
                Customer = customer,
                Product = ProductCode.Of(Product(account.Currency, paysInterest: false)),
                FirstOpenedOn = asAt.AddDays(-30),
                UnusedSince = asAt,
                Balance = Primitives.Money.Of(account.Balance, Primitives.Currency.FromCode(account.Currency)),
            });
        }
    }

    public async Task<DateOnly> BusinessDate() => (await Picture()).Date;

    public async Task SetBusinessDate(DateOnly date)
    {
        var (now, _) = await Picture();
        if (date <= now)
        {
            throw new ArgumentException($"The business date of the new core is {Text(now)}, and moves on only.", nameof(date));
        }

        await Do("closed-business-dates", new { businessDate = Text(date.AddDays(-1)) }, "recorded");
        await PictureOnceItIs(date, "open");
    }

    public async Task<ITestAccount> NewAccount(string currency, bool oldEnough, bool paysInterest)
    {
        if (!oldEnough)
        {
            return new Account(this, await Open(currency, paysInterest), currency);
        }

        if (currency != "NZD" || paysInterest)
        {
            throw new ArgumentException("The accounts that are old enough are in NZD, and pay no interest.", nameof(oldEnough));
        }

        return _oldAccounts.TryDequeue(out var number)
            ? new Account(this, number, currency)
            : throw new InvalidOperationException($"Every account that is old enough is in use: the test backend opens {OldAccounts} of them, which are too few.");
    }

    /// <summary>
    /// The business date stays closing: the accrual step of its close waits for a row that a transaction of the test backend holds, and is taken up again and again
    /// for as long as it does (R31).
    /// </summary>
    public async Task StopTakingBookings()
    {
        var (date, _) = await Picture();
        if (_accountOfTheHook is null)
        {
            throw NoSuchState();
        }

        _held = new SqlConnection(_database.Core);
        await _held.OpenAsync();
        var transaction = (SqlTransaction)await _held.BeginTransactionAsync();
        await using var hold = new SqlCommand(
            "SELECT accrued.AccountId FROM core.AccruedInterest AS accrued WITH (UPDLOCK, ROWLOCK) " +
            "WHERE accrued.AccountId = (SELECT AccountId FROM core.Account WHERE AccountNumber = @number)",
            _held,
            transaction);
        hold.Parameters.AddWithValue("@number", _accountOfTheHook);
        if (await hold.ExecuteScalarAsync() is null)
        {
            throw new InvalidOperationException($"The account {_accountOfTheHook} has no accrued interest that a close would write.");
        }

        await Do("closed-business-dates", new { businessDate = Text(date) }, "recorded");
        await PictureOnceItIs(date, "closing");
    }

    /// <summary>Lets the row go, by the end of the transaction, and waits until the date has closed.</summary>
    public async Task TakeBookingsAgain()
    {
        var (date, _) = await Picture();
        await LetGo();
        await PictureOnceItIs(date.AddDays(1), "open");
    }

    public Task GoAway() => throw NoSuchState();

    public Task ComeBack() => throw NoSuchState();

    public Task LoseTheNextAnswer() => throw NoSuchState();

    public async ValueTask DisposeAsync() => await LetGo();

    private static NotSupportedException NoSuchState() => new("The new core cannot be put into this state. A test that needs it is made for the backends that have it.");

    private static string SettlementAccount(string currency) => $"1010-{currency}";

    private static string Product(string currency, bool paysInterest) => paysInterest ? $"S{currency}" : $"C{currency}";

    private static object Money(decimal amount, string currency) => new { amount = amount.ToString("0.00", CultureInfo.InvariantCulture), currency };

    private static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string NewId() => Guid.NewGuid().ToString("N")[..16];

    private async Task LetGo()
    {
        if (_held is not null)
        {
            await _held.DisposeAsync();
            _held = null;
        }
    }

    private async Task<string> Open(string currency, bool paysInterest)
    {
        var opened = await Do("accounts", new { requestId = NewId(), customerNumber = _customer, productCode = Product(currency, paysInterest) }, "opened");
        return opened.GetProperty("accountNumber").GetString()!;
    }

    private async Task<(DateOnly Date, string State)> Picture()
    {
        var picture = await Read("business-date");
        return (DateOnly.Parse(picture.GetProperty("businessDate").GetString()!, CultureInfo.InvariantCulture), picture.GetProperty("state").GetString()!);
    }

    private async Task PictureOnceItIs(DateOnly date, string state)
    {
        var clock = Stopwatch.StartNew();
        while (await Picture() is var picture && picture != (date, state))
        {
            if (clock.Elapsed >= Limit)
            {
                throw new TimeoutException($"The new core is not {state} on {Text(date)} after {Limit.TotalSeconds} seconds: it is {picture.State} on {Text(picture.Date)}.");
            }

            await Task.Delay(Pause);
        }
    }

    /// <summary>
    /// Asks an operator route for something, and gives back its result, which has this outcome, or says that it was so already. A core that takes no business at the
    /// moment is asked again: each of these requests is harmless to repeat.
    /// </summary>
    private async Task<JsonElement> Do(string path, object body, string outcome)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            using var response = await _operator!.PostAsJsonAsync($"/operator/core/{path}", body);
            var text = await response.Content.ReadAsStringAsync();
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable && clock.Elapsed < Waiting.Limit)
            {
                await Task.Delay(Pause);
                continue;
            }

            var result = Result(path, response.StatusCode, text);
            var got = result.GetProperty("outcome").GetString()!;
            return got == outcome || got.StartsWith("already", StringComparison.Ordinal)
                ? result
                : throw new InvalidOperationException($"{path} was not {outcome}: {text}");
        }
    }

    private async Task<JsonElement> Read(string path)
    {
        using var response = await _operator!.GetAsync($"/operator/core/{path}");
        return Result(path, response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static JsonElement Result(string path, HttpStatusCode status, string text)
    {
        if (status != HttpStatusCode.OK)
        {
            throw new InvalidOperationException($"{path} answered {(int)status}: {text}");
        }

        using var json = JsonDocument.Parse(text);
        return json.RootElement.Clone();
    }

    private sealed partial class Account(NewCoreTestBackend core, string number, string currency) : ITestAccount
    {
        private string? _freeze;
        private decimal _shift;

        public string Number => number;

        public string Currency => currency;

        public Task<BookedMovement> Credit(decimal amount, DateOnly? valueDate = null) => Post("credits", amount, valueDate);

        public Task<BookedMovement> Debit(decimal amount, DateOnly? valueDate = null) => Post("debits", amount, valueDate);

        /// <summary>Ends the business date, so that the account has earned a day's interest, and has it paid at once (R30).</summary>
        public async Task<InterestAndTax> PayInterest()
        {
            await core.SetBusinessDate((await core.BusinessDate()).AddDays(1));
            await core.Do("interest-payments", new { accountNumber = number }, "paid");
            var lines = await Lines();
            return new InterestAndTax(LastOf("interest"), LastOf("tax"));

            decimal LastOf(string kind) => Amount(lines.Last(line => line.GetProperty("postingKind").GetString() == kind).GetProperty("amount"));
        }

        public Task Undo(BookedMovement movement) =>
            core.Do("reversals", new { postingReference = $"OP-{NewId()}", reversesPostingId = movement.Handle }, "posted");

        public async Task<int> MovementsAskedFor() => (await Lines()).Count(line => BookingReference().IsMatch(line.GetProperty("postingReference").GetString()!));

        public async Task<decimal> Balance() => Amount((await core.Read($"accounts/{number}")).GetProperty("balance"));

        public Task Close() =>
            core.Do("account-state-changes", new { requestId = NewId(), accountNumber = number, accountState = "closed", reason = "Closed by a contract test" }, "changed");

        public async Task Block(BlockedBookings bookings)
        {
            var blocks = bookings switch
            {
                BlockedBookings.Debits => "debits",
                BlockedBookings.Both => "allActivity",
                _ => throw NoSuchState(),
            };
            await Unblock();
            var placed = await core.Do("account-freezes", new { requestId = NewId(), accountNumber = number, blocks, reason = "Blocked by a contract test" }, "placed");
            _freeze = placed.GetProperty("accountFreezeId").GetString();
        }

        public async Task Unblock()
        {
            if (_freeze is not null)
            {
                await core.Do("lifted-account-freezes", new { accountFreezeId = _freeze, reason = "Unblocked by a contract test" }, "lifted");
                _freeze = null;
            }
        }

        public async Task DifferBy(decimal amount)
        {
            await Shift(amount);
            _shift += amount;
        }

        public async Task PutRight()
        {
            await Shift(-_shift);
            _shift = 0m;
        }

        /// <summary>The form that the bank gives a booking reference (CH4 R16).</summary>
        [GeneratedRegex(@"\AMB-[0-9a-f]{32}\z")]
        private static partial Regex BookingReference();

        private static decimal Amount(JsonElement money) => decimal.Parse(money.GetProperty("amount").GetString()!, NumberStyles.Number, CultureInfo.InvariantCulture);

        private async Task<BookedMovement> Post(string path, decimal amount, DateOnly? valueDate)
        {
            var posting = new Dictionary<string, object>
            {
                ["postingReference"] = $"OP-{NewId()}",
                ["accountNumber"] = number,
                ["amount"] = Money(amount, currency),
                ["glAccountNumber"] = SettlementAccount(currency),
            };
            if (valueDate is { } date)
            {
                posting["valueDate"] = Text(date);
            }

            return new BookedMovement((await core.Do(path, posting, "posted")).GetProperty("postingId").GetString()!);
        }

        /// <summary>Every line of the account, which the route gives 100 at a time.</summary>
        private async Task<IReadOnlyList<JsonElement>> Lines()
        {
            var lines = new List<JsonElement>();
            while (true)
            {
                var page = await core.Read($"accounts/{number}/lines/{lines.Count}");
                lines.AddRange(page.GetProperty("lines").EnumerateArray());
                if (lines.Count >= page.GetProperty("lastLineNumber").GetInt64())
                {
                    return lines;
                }
            }
        }

        /// <summary>Changes the kept balance alone, which is the one figure of the new core that is updated in place (ADR 0008 point 36).</summary>
        private async Task Shift(decimal amount)
        {
            await using var connection = new SqlConnection(core._database.Core);
            await connection.OpenAsync();
            await using var update = new SqlCommand(
                "UPDATE core.AccountBalance SET KeptBalance = KeptBalance + @amount WHERE AccountId = (SELECT AccountId FROM core.Account WHERE AccountNumber = @number)",
                connection);
            update.Parameters.AddWithValue("@amount", amount);
            update.Parameters.AddWithValue("@number", number);
            if (await update.ExecuteNonQueryAsync() != 1)
            {
                throw new InvalidOperationException($"The account {number} has no balance to change.");
            }
        }
    }
}
