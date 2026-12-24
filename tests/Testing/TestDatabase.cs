using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;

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
    /// Moves the business date on by a number of days, each by a close of the ledger (CL1 R30). The shared test database keeps its
    /// business date: other tests read it.
    /// </summary>
    /// <param name="days">The number of days.</param>
    /// <param name="clock">The system time of the closes. None is the real one.</param>
    public async Task MoveTheBusinessDateOn(int days, TimeProvider? clock = null)
    {
        if (_isShared)
        {
            throw new InvalidOperationException("The business date of the shared test database is not moved: other tests read it.");
        }

        var (calendar, time) = (new BankCalendar(FirstBusinessDate.Zone, EodStartTime.Midnight), clock ?? TimeProvider.System);
        var closing = new BusinessDateClosing(LedgerStore.Transactions(Core), calendar, time, NullLogger<BusinessDateClosing>.Instance);
        for (var day = 0; day < days; day++)
        {
            var picture = await new BusinessDateReading(LedgerStore.Contexts(Core), calendar, time).Picture(CancellationToken.None);
            var date = picture.Current?.Date ?? throw new InvalidOperationException("The test database has no first business date.");
            if (await closing.Close(date, CancellationToken.None) is var outcome and not CloseOutcome.Closed)
            {
                throw new InvalidOperationException($"The business date {date} did not close: {outcome}.");
            }
        }
    }

    public ValueTask DisposeAsync() => _release(this);
}
