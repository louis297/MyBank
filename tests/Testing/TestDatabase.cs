using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Eod;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Store;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Platform;

namespace MyBank.Testing;

/// <summary>
/// A database on the test server, provisioned, with the carried set applied unless it was asked for empty
/// (SK2 R26). Tests connect as the module logins; the owner's connection string is for fixtures and for running
/// the applicator. Disposing a fresh test database drops it; disposing the shared one does nothing.
/// </summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private readonly bool _isShared;
    private readonly Func<TestDatabase, ValueTask> _release;

    internal TestDatabase(string name, string owner, string core, string channels, string payments, bool isShared, Func<TestDatabase, ValueTask> release)
    {
        Name = name;
        Owner = owner;
        Core = core;
        Channels = channels;
        Payments = payments;
        _isShared = isShared;
        _release = release;
    }

    public string Name { get; }

    /// <summary>The owner login's connection string.</summary>
    public string Owner { get; }

    /// <summary>The connection string of the module login of the new core.</summary>
    public string Core { get; }

    /// <summary>The connection string of the module login of the channel layer.</summary>
    public string Channels { get; }

    /// <summary>The connection string of the module login of the payments module.</summary>
    public string Payments { get; }

    /// <summary>
    /// Moves the business date on by a number of days, each by a run of EOD with the steps that the hosts compose, under the EOD lock (CL1 R30,
    /// PE3 R29). So a date that it closed has a proof run, as one that a host closed has. The shared test database keeps its business date: other
    /// tests read it.
    /// </summary>
    /// <param name="days">The number of days.</param>
    /// <param name="clock">The system time of the runs. None is the real one.</param>
    /// <param name="taxRule">The tax rule of the core. None is that of the hosts (PE4 R28).</param>
    public async Task MoveTheBusinessDateOn(int days, TimeProvider? clock = null, ITaxRule? taxRule = null)
    {
        if (_isShared)
        {
            throw new InvalidOperationException("The business date of the shared test database is not moved: other tests read it.");
        }

        var (calendar, time) = (new BankCalendar(FirstBusinessDate.Zone, EodStartTime.Midnight), clock ?? TimeProvider.System);
        using var meters = new Meters();
        var running = Running(calendar, time, meters, taxRule ?? new NewZealandTaxRule());
        await using var connection = await EodStore.Contexts(Core).OpenConnection(CancellationToken.None);
        await using var held = await SessionLock.TryTake(connection, EodTick.LockName, CancellationToken.None)
            ?? throw new InvalidOperationException("Another EOD is at work on the test database.");
        for (var day = 0; day < days; day++)
        {
            var picture = await new BusinessDateReading(LedgerStore.Contexts(Core), calendar, time).Picture(CancellationToken.None);
            var date = picture.Current?.Date ?? throw new InvalidOperationException("The test database has no first business date.");
            if (await running.Run(date, CancellationToken.None, CancellationToken.None) is var outcome and not EodRunOutcome.Closed)
            {
                throw new InvalidOperationException($"The business date {date} did not close: {outcome}.");
            }
        }
    }

    /// <summary>What makes a run, as the module login, with the list of steps that the hosts compose.</summary>
    private EodRunning Running(BankCalendar calendar, TimeProvider time, Meters meters, ITaxRule taxRule)
    {
        var (transactions, taking) = (LedgerStore.Transactions(Core), new BusinessDateTaking(calendar, time));
        var trialBalances = new TrialBalanceReading(transactions);
        var proving = new BooksProving(
            transactions,
            trialBalances,
            new SubledgerComparing(transactions, trialBalances, new AccountTotalsReading()),
            taking,
            time,
            meters,
            NullLogger<BooksProving>.Instance);
        var (interest, engine) = (InterestStore.Contexts(Core), new PostingEngine(taking, time));
        var rates = new RatesReading(ProductsStore.Contexts(Core), DayCounts.OfTheNewCore);
        var accounts = new AccountsWithProductsReading(AccountsStore.Contexts(Core));
        var bankPostings = new BankPostings(taking, engine, new PostingReading(LedgerStore.Contexts(Core)));
        var backDated = new BackDatedLinesReading(LedgerStore.Contexts(Core));
        var paying = new Paying(
            transactions, interest, rates, accounts, new TaxAssessing(new HeldTaxDataReading(interest), taxRule), bankPostings, backDated, time, meters, NullLogger<Paying>.Instance);
        var accruing = new Accruing(transactions, interest, rates, accounts, engine, meters, NullLogger<Accruing>.Instance);
        var ledger = LedgerStore.Contexts(Core);
        var adjusting = new Adjusting(
            transactions, interest, rates, accounts, backDated, new ManyAccountSumsReading(ledger), engine, meters, NullLogger<Adjusting>.Instance);
        var makingDormant = new MakingDormant(
            transactions, AccountsStore.Contexts(Core), new ProductReading(ProductsStore.Contexts(Core)), accounts, time, meters, NullLogger<MakingDormant>.Instance);
        return new EodRunning(
            new BusinessDateClosing(transactions, calendar, time, NullLogger<BusinessDateClosing>.Instance),
            new RunRecord(transactions, EodStore.Contexts(Core), time),
            EodSteps.OfTheBank(paying, accruing, adjusting, makingDormant, proving),
            meters,
            NullLogger<EodRunning>.Instance);
    }

    public ValueTask DisposeAsync() => _release(this);
}
