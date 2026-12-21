using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Intake;

/// <summary>
/// What a transaction of intake did to a feed's stop (CH2 R44 to R46): the reason the row held before, the reason it
/// holds now (none when the feed is not stopped), and what the alert names: the item's source reference and the
/// adapter's text, or the two balances of a check that did not agree.
/// </summary>
public sealed record StopChange(
    string? Before,
    string? After,
    SourceReference? Item = null,
    string? Text = null,
    Money? FeedBalance = null,
    Money? BackendBalance = null);

/// <summary>
/// The alert (CH2 R46): a log entry, after the transaction has committed, and the counter
/// <c>mybank.channels.feed.stops</c> of the meter <c>MyBank.Channels</c> when a feed that was not stopped stops. No
/// message is sent to anyone.
/// </summary>
public sealed class FeedAlerts(ILogger<FeedAlerts> logger, IMeterFactory meters)
{
    public const string MeterName = "MyBank.Channels";
    public const string StopsCounter = "mybank.channels.feed.stops";

    private readonly ILogger<FeedAlerts> _logger = logger;
    private readonly Counter<long> _stops = meters.Create(MeterName).CreateCounter<long>(StopsCounter, description: "Feeds that stopped.");

    /// <summary>Raises what the change of a committed transaction calls for.</summary>
    public void Raise(AccountNumber account, StopChange change) => throw new NotImplementedException();
}
