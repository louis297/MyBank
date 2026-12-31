using System.Diagnostics;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.TakingOn;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Batches;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Migration.Domain;
using MyBank.Migration.Loading;

namespace MyBank.Migration.Tests.Support;

/// <summary>What a test does to a load from outside: nothing that the core gives, only an end.</summary>
public sealed class KilledException : Exception;

/// <summary>
/// MG5 R37: the core of a load, with something of the test's before and after each of its calls. It keeps what was asked for, in the order of the calls.
/// </summary>
/// <param name="core">The core.</param>
/// <param name="before">Is run before each call, with its number from 1.</param>
/// <param name="after">Is run after each call was answered, with its number from 1.</param>
internal sealed class Calls(ICoreOfALoad core, Func<int, Task>? before = null, Func<int, Task>? after = null) : ICoreOfALoad
{
    private readonly List<string> _asked = [];

    /// <summary>How long the calls of each kind took, and how many there were, in the order in which each kind came first.</summary>
    public OrderedDictionary<string, (int Calls, TimeSpan Took)> Times { get; } = [];

    /// <summary>One text for each call: what it was, and the numbers that it named.</summary>
    public IReadOnlyList<string> Asked => _asked;

    public Task<BeginBatchOutcome> Begin(Package package, CancellationToken cancellationToken) => Call("begin", () => core.Begin(package, cancellationToken));

    public Task<TakeCustomersOnOutcome> TakeOn(Package package, IReadOnlyList<CustomerToTakeOn> page, CancellationToken cancellationToken) =>
        Call($"customers {string.Join(' ', page.Select(customer => customer.Number))}", () => core.TakeOn(package, page, cancellationToken));

    public Task<SetTaxDataOutcome> Set(Package package, CustomerNumber customer, TaxData taxData, CancellationToken cancellationToken) =>
        Call($"tax-data {customer}", () => core.Set(package, customer, taxData, cancellationToken));

    public Task<TakeAccountsOnOutcome> TakeOn(
        Package package, IReadOnlyList<MigrationTransitAccount> transitAccounts, IReadOnlyList<AccountWithInterest> page, CancellationToken cancellationToken) =>
        Call($"accounts {string.Join(' ', page.Select(account => account.Account.Number))}", () => core.TakeOn(package, transitAccounts, page, cancellationToken));

    public Task<GlOpeningPostingOutcome> Post(Package package, PackageGlBalance balance, GlAccountNumber transitAccount, CancellationToken cancellationToken) =>
        Call($"gl-account {balance.GlAccount}", () => core.Post(package, balance, transitAccount, cancellationToken));

    public Task<EndBatchOutcome> End(Package package, CancellationToken cancellationToken) => Call("end", () => core.End(package, cancellationToken));

    private async Task<T> Call<T>(string what, Func<Task<T>> call)
    {
        _asked.Add(what);
        var number = _asked.Count;
        await (before?.Invoke(number) ?? Task.CompletedTask);
        var began = Stopwatch.GetTimestamp();
        var answer = await call();
        var kind = what.Split(' ')[0];
        var (calls, took) = Times.GetValueOrDefault(kind);
        Times[kind] = (calls + 1, took + Stopwatch.GetElapsedTime(began));
        await (after?.Invoke(number) ?? Task.CompletedTask);
        return answer;
    }
}
