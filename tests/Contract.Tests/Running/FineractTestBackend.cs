using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MyBank.FineractStandIn;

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

    public static async Task<ITestBackend> Start()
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

    public DateOnly BusinessDate => _standIn.BusinessDate!.Value;

    public Task SetBusinessDate(DateOnly date)
    {
        _standIn.BusinessDate = date;
        return Task.CompletedTask;
    }

    public Task<ITestAccount> NewAccount(string currency = "NZD")
    {
        lock (_gate)
        {
            if (!_products.TryGetValue(currency, out var product))
            {
                product = _standIn.AddProduct($"C{currency}", currency, decimalPlaces: 2, ControlAccount);
                _products.Add(currency, product);
            }

            var account = _standIn.AddAccount($"99-0001-{++_accounts:0000000}-000", product);
            return Task.FromResult<ITestAccount>(new Account(account));
        }
    }

    public Task StopTakingBookings() => throw new NotImplementedException();

    public Task TakeBookingsAgain() => throw new NotImplementedException();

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

        public Task<BookedMovement> Credit(decimal amount, DateOnly? valueDate, MovementSort sort) => Booked(sort switch
        {
            MovementSort.Ordinary => account.Deposit(amount, valueDate),
            MovementSort.Interest => account.PostInterest(amount, valueDate),
            _ => throw new ArgumentException($"Fineract books no credit of the sort {sort}.", nameof(sort)),
        });

        public Task<BookedMovement> Debit(decimal amount, DateOnly? valueDate, MovementSort sort) => Booked(sort switch
        {
            MovementSort.Ordinary => account.Withdraw(amount, valueDate),
            MovementSort.Tax => account.WithholdTax(amount, valueDate),
            _ => throw new ArgumentException($"Fineract books no debit of the sort {sort}.", nameof(sort)),
        });

        public Task<InterestAndTax> PayInterest() => throw new NotImplementedException();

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
