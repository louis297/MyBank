using System.Collections.Concurrent;
using Microsoft.Data.SqlClient;
using MyBank.Backends.Port.Domain;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;
using AccountNumber = MyBank.Core.Accounts.Domain.AccountNumber;
using PortAccountNumber = MyBank.Backends.Port.Domain.AccountNumber;

namespace MyBank.Backends.NewCore.Tests.Support;

/// <summary>
/// What the tests of the adapter share (MG1 R33): the core that the tests of Core.Accounts have, with their use cases and the checks that end each test, and
/// the adapter over it, made from the core's public interface as a host makes it.
/// </summary>
public abstract class AdapterFixture : RestraintFixture
{
    /// <summary>What the adapter handed the host for its log, at level Error.</summary>
    protected ConcurrentQueue<string> ErrorLines { get; } = new();

    /// <summary>The adapter over the core of the test.</summary>
    protected NewCoreBackend Backend => Over(Database.Core);

    /// <summary>The adapter over a core whose store is not there.</summary>
    protected NewCoreBackend WithNoStore => Over(NoStore);

    /// <summary>The connection string of a database that the test server does not have.</summary>
    private string NoStore => new SqlConnectionStringBuilder(Database.Core) { InitialCatalog = "MyBankTest_NotThere", ConnectTimeout = 5 }.ConnectionString;

    /// <summary>The settlement account of each currency, by the last part of its setting. A test that books names one that is there.</summary>
    protected Dictionary<string, string?> SettlementAccounts { get; } = new() { ["NZD"] = "NOT-IN-THE-CHART" };

    /// <summary>The adapter over the core of the test, which waits no longer than this for a lock.</summary>
    protected NewCoreBackend WaitingFor(TimeSpan lockTimeout) => Over(Database.Core, lockTimeout);

    private NewCoreBackend Over(string core, TimeSpan? lockTimeout = null)
    {
        var (transactions, ledger) = (LedgerStore.Transactions(core, lockTimeout), LedgerStore.Contexts(core));
        return new(
            new AccountLinesReading(transactions, new AccountLines()),
            new AccountReading(AccountsStore.Contexts(core)),
            new AccountPostings(transactions, Taking, new PostingEngine(Taking, Clock), new PostingReading(ledger), PostingLog),
            Rule,
            new BusinessDateReading(ledger, Calendar, Clock),
            NewCoreSettings.From(_ => SettlementAccounts),
            ErrorLines.Enqueue);
    }

    protected static PortAccountNumber OnThePort(AccountNumber number) => PortAccountNumber.Of(number.Value);

    /// <summary>An account number that the rule reads and that no account has.</summary>
    protected AccountNumber Nobodys() => Enumerable.Range(40_000, 11).Select(Rule.Issue).OfType<IssuedAccountNumber.Issued>().First().Number;

    /// <summary>The page of the activity of an account after a position, or from its first activity.</summary>
    protected async Task<ActivityPage> PageOf(AccountNumber account, string? after = null)
    {
        var answer = await Backend.ActivityAfter(OnThePort(account), after is null ? null : IntakePosition.Of(after), CancellationToken.None);
        Assert.That(answer, Is.InstanceOf<ActivityAnswer.Found>());
        return ((ActivityAnswer.Found)answer).Page;
    }

    /// <summary>The activity of an account that fits on one page.</summary>
    protected async Task<IReadOnlyList<ActivityItem>> ItemsOf(AccountNumber account)
    {
        var page = await PageOf(account);
        Assert.That(page.IsLast, Is.True);
        return page.Items;
    }

    /// <summary>The source reference of the line of a posting at a place.</summary>
    protected static SourceReference Source(Posting posting, int place) => SourceReference.Of("newcore", $"{posting.Id}.{place}");

    /// <summary>What a movement adds to the balance of its account.</summary>
    protected static decimal Signed(ActivityItem item) => item is Movement movement
        ? movement.Direction == Direction.Credit ? movement.Amount.Amount : -movement.Amount.Amount
        : throw new AssertionException($"{item} is no movement.");
}
