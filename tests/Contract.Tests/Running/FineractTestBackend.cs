using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MyBank.FineractStandIn;
using MyBank.Testing;

namespace MyBank.Contract.Tests;

/// <summary>
/// The test backend for Fineract (CH3 R30): a Fineract stand-in in the test's process (CH9 R31). No other file of this
/// project names the stand-in.
/// </summary>
internal sealed partial class FineractTestBackend : ITestBackend
{
    private const string Tenant = "default";
    private const string User = "mifos";
    private const long ControlAccount = 3;

    /// <summary>The states that not every backend has. The stand-in has all but one: Fineract knows no business date that is closing.</summary>
    public const BackendStates States =
        BackendStates.OutOfReach | BackendStates.AnswerLost | BackendStates.BlockedForCreditsAlone | BackendStates.LaterValueDate;

    private readonly StandIn _standIn;
    private readonly string _password;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, long> _products = [];
    private int _accounts;

    private FineractTestBackend(StandIn standIn, string password)
    {
        _standIn = standIn;
        _password = password;
        _standIn.BusinessDate = new DateOnly(2026, 12, 7);
    }

    /// <param name="_">The database of the bank under test, in which Fineract keeps nothing.</param>
    public static async Task<ITestBackend> Start(TestDatabase _)
    {
        var password = RandomNumberGenerator.GetString("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", 32);
        return new FineractTestBackend(await StandIn.Start(Tenant, User, password), password);
    }

    public IReadOnlyDictionary<string, string> Settings => new Dictionary<string, string>
    {
        ["Backend__Name"] = "fineract",
        ["Fineract__BaseUrl"] = _standIn.BaseAddress.AbsoluteUri,
        ["Fineract__Tenant"] = Tenant,
        ["Fineract__User"] = User,
        ["Fineract__Password"] = _password,
    };

    /// <summary>The stand-in needs nothing of the bank.</summary>
    public Task BankApiIsAlive(HttpClient operatorRoutes) => Task.CompletedTask;

    public Task<DateOnly> BusinessDate() => Task.FromResult(_standIn.BusinessDate!.Value);

    public Task SetBusinessDate(DateOnly date)
    {
        _standIn.BusinessDate = date;
        return Task.CompletedTask;
    }

    /// <summary>Any account of the stand-in is old enough, and is paid interest when the test says so.</summary>
    public Task<ITestAccount> NewAccount(string currency, bool oldEnough, bool paysInterest)
    {
        lock (_gate)
        {
            if (!_products.TryGetValue(currency, out var product))
            {
                product = _standIn.AddProduct($"C{currency}", currency, decimalPlaces: 2, ControlAccount);
                _products.Add(currency, product);
            }

            // The numbers of the legacy bank are ones that the core's rule takes, and so are these: an account may go on in the new core (CO2 R30).
            var account = _standIn.AddAccount(TakingOnFixtures.NumberKeptElsewhere(++_accounts).Value, product);
            return Task.FromResult<ITestAccount>(new Account(account));
        }
    }

    /// <summary>Fineract has no state in which it is read and takes no booking: out of reach it takes none.</summary>
    public Task StopTakingBookings() => GoAway();

    public Task TakeBookingsAgain() => ComeBack();

    public Task GoAway()
    {
        _standIn.GoAway();
        return Task.CompletedTask;
    }

    public Task ComeBack()
    {
        _standIn.ComeBack();
        return Task.CompletedTask;
    }

    public Task LoseTheNextAnswer()
    {
        _standIn.BookNextWriteAndGiveNoResponse();
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => _standIn.DisposeAsync();

    private sealed partial class Account(StandInAccount account) : ITestAccount
    {
        private decimal _shift;

        public string Number => account.AccountNumber;

        public string Currency => account.Currency;

        public Task<BookedMovement> Credit(decimal amount, DateOnly? valueDate) => Booked(account.Deposit(amount, valueDate));

        public Task<BookedMovement> Debit(decimal amount, DateOnly? valueDate) => Booked(account.Withdraw(amount, valueDate));

        public Task<InterestAndTax> PayInterest()
        {
            var paid = new InterestAndTax(1.23m, 0.35m);
            account.PostInterest(paid.Interest);
            account.WithholdTax(paid.Tax);
            return Task.FromResult(paid);
        }

        public Task Undo(BookedMovement movement)
        {
            account.Undo(long.Parse(movement.Handle, CultureInfo.InvariantCulture));
            return Task.CompletedTask;
        }

        public Task<int> MovementsAskedFor() =>
            Task.FromResult(account.Transactions.Count(transaction => transaction.ExternalId is { } id && BookingReference().IsMatch(id)));

        public Task<decimal> Balance() => Task.FromResult(account.Balance);

        public Task Close()
        {
            account.Close();
            return Task.CompletedTask;
        }

        public Task Block(BlockedBookings bookings)
        {
            account.Block(bookings switch
            {
                BlockedBookings.Debits => AccountBlock.Debits,
                BlockedBookings.Credits => AccountBlock.Credits,
                _ => AccountBlock.Both,
            });
            return Task.CompletedTask;
        }

        public Task Unblock()
        {
            account.Unblock();
            return Task.CompletedTask;
        }

        public Task DifferBy(decimal amount)
        {
            account.ShiftBalance(amount);
            _shift += amount;
            return Task.CompletedTask;
        }

        public Task PutRight()
        {
            account.ShiftBalance(-_shift);
            _shift = 0m;
            return Task.CompletedTask;
        }

        /// <summary>The form that the bank gives a booking reference (CH4 R16).</summary>
        [GeneratedRegex(@"\AMB-[0-9a-f]{32}\z")]
        private static partial Regex BookingReference();

        private static Task<BookedMovement> Booked(long transaction) =>
            Task.FromResult(new BookedMovement(transaction.ToString(CultureInfo.InvariantCulture)));
    }
}
