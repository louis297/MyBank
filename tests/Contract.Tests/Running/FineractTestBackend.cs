using System.Security.Cryptography;
using MyBank.FineractStandIn;

namespace MyBank.Contract.Tests;

/// <summary>
/// The test backend for Fineract (CH3 R30): a Fineract stand-in in the test's process (CH9 R31). No other file of this
/// project names the stand-in.
/// </summary>
internal sealed class FineractTestBackend : ITestBackend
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

    public Task SetBusinessDate(DateOnly date) => Task.CompletedTask;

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

    public Task GoAway() => Task.CompletedTask;

    public Task ComeBack() => Task.CompletedTask;

    public ValueTask DisposeAsync() => _standIn.DisposeAsync();

    private sealed class Account(StandInAccount account) : ITestAccount
    {
        public string Number => account.AccountNumber;

        public string Currency => account.Currency;

        public Task<BookedMovement> Credit(decimal amount, DateOnly? valueDate, MovementSort sort) => Task.FromResult(new BookedMovement("0"));

        public Task<BookedMovement> Debit(decimal amount, DateOnly? valueDate, MovementSort sort) => Task.FromResult(new BookedMovement("0"));

        public Task Undo(BookedMovement movement) => Task.CompletedTask;

        public Task<decimal> Balance() => Task.FromResult(account.Balance);

        public Task DifferBy(decimal amount) => Task.CompletedTask;

        public Task PutRight() => Task.CompletedTask;
    }
}
