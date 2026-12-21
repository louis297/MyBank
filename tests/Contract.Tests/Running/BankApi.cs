using System.Security.Cryptography;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Contract.Tests;

/// <summary>
/// bank-api started as a process of its own, as Hosts.Tests starts a host (CH1 R27): the module connection strings of
/// a test database, the backend's variables, and one stand-in credential that the test made.
/// </summary>
public sealed class BankApi : IAsyncDisposable
{
    private BankApi(HostProcess process, string secret)
    {
        Process = process;
        Secret = secret;
    }

    public HostProcess Process { get; }

    /// <summary>The secret of the one stand-in credential, made for this run.</summary>
    public string Secret { get; }

    public static async Task<BankApi> Start(string backend)
    {
        var database = await TestRun.SharedDatabase();
        var secret = RandomNumberGenerator.GetString("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", 32);
        var variables = new Dictionary<string, string>(Backends.Variables(backend))
        {
            ["ConnectionStrings__Core"] = database.Core,
            ["ConnectionStrings__Channels"] = database.Channels,
            ["ConnectionStrings__Payments"] = database.Payments,
            ["Channels__StandInCredentials__contract-tests"] = secret,
        };
        var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);
        if (!await process.WaitUntilAlive())
        {
            await process.DisposeAsync();
            Assert.Fail($"bank-api did not start. It wrote:\n{process.Output}");
        }

        return new BankApi(process, secret);
    }

    public ValueTask DisposeAsync() => Process.DisposeAsync();
}
