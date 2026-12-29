using MyBank.Testing;

namespace MyBank.Contract.Tests;

/// <summary>
/// The test backend for the new core (MG1 R28 to R31), which is in the hosts of the bank under test themselves. No other file of this project names the new core.
/// </summary>
internal sealed class NewCoreTestBackend : ITestBackend
{
    /// <summary>The states that not every backend has. The new core has none of them.</summary>
    public const BackendStates States = BackendStates.None;

    /// <param name="_">The database of the bank under test.</param>
    public static Task<ITestBackend> Start(TestDatabase _) => Task.FromResult<ITestBackend>(new NewCoreTestBackend());

    public IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
    {
        ["Backend__Name"] = "newcore",
        ["NewCore__SettlementAccounts__NZD"] = "1010-NZD",
        ["NewCore__SettlementAccounts__USD"] = "1010-USD",
        ["Core__Eod__Interval"] = "00:00:01",
    };

    public Task BankApiIsAlive(HttpClient operatorRoutes) => Task.CompletedTask;

    public Task<DateOnly> BusinessDate() => throw new NotImplementedException();

    public Task SetBusinessDate(DateOnly date) => throw new NotImplementedException();

    public Task<ITestAccount> NewAccount(string currency, bool oldEnough, bool paysInterest) => throw new NotImplementedException();

    public Task StopTakingBookings() => throw new NotImplementedException();

    public Task TakeBookingsAgain() => throw new NotImplementedException();

    public Task GoAway() => throw new NotImplementedException();

    public Task ComeBack() => throw new NotImplementedException();

    public Task LoseTheNextAnswer() => throw new NotImplementedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
