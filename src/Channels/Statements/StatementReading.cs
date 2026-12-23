using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Statements;

/// <summary>What reading the statement of a date answered (CH8 R24 and R25).</summary>
public abstract record ReadStatementOutcome
{
    private ReadStatementOutcome()
    {
    }

    /// <summary>The date has ended for the feed, and this is its statement.</summary>
    public sealed record Ended(Statement Of) : ReadStatementOutcome;

    /// <summary>The caller may not use the account, or it has no feed. It does not say which (CH3 R17).</summary>
    public sealed record UnknownAccount : ReadStatementOutcome;

    /// <summary>The date is before the feed's first statement.</summary>
    public sealed record UnknownStatement : ReadStatementOutcome;

    /// <summary>The date has not ended for the feed. It does not say which date is open.</summary>
    public sealed record NotReady : ReadStatementOutcome;

    /// <summary>The date has not ended for the feed, and the feed is stopped. It says not why, and not since when.</summary>
    public sealed record Stopped : ReadStatementOutcome;
}

/// <summary>
/// The use case that reads the statement of an account for a business date (CH8 R24 to R26), from the channels module
/// schema alone. It makes at most three reads. It opens no transaction, takes no lock, and is given no backend.
/// </summary>
public sealed class StatementReading(ModuleContexts<ChannelsDbContext> contexts)
{
    /// <summary>The statement of the date. The caller is a corporate customer, by its id (CH7 R11).</summary>
    public Task<ReadStatementOutcome> Read(string caller, AccountNumber account, BusinessDate date, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{contexts}, {caller}, {account}, {date}, {cancellationToken}");
}
