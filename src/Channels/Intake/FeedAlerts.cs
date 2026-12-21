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
    public void Raise(AccountNumber account, StopChange change)
    {
        if (change.After is null)
        {
            if (change.Before is not null)
            {
                _logger.LogInformation("The feed of {Account} started again: its check agreed. It was stopped for {Reason}.", account.Text, change.Before);
            }

            return;
        }

        if (change.Before == change.After)
        {
            _logger.LogWarning("The feed of {Account} is still stopped, for {Reason}.{Details}", account.Text, change.After, Details(change));
            return;
        }

        _logger.LogError("The feed of {Account} stopped, for {Reason}.{Details}", account.Text, change.After, Details(change));
        if (change.Before is null)
        {
            _stops.Add(1, new KeyValuePair<string, object?>("reason", change.After));
        }
    }

    /// <summary>The item's source reference and the adapter's text, or the two balances of a check.</summary>
    private static string Details(StopChange change)
    {
        var details = string.Empty;
        if (change.Item is not null)
        {
            details += $" The item is {change.Item}.";
        }

        if (change.Text is not null)
        {
            details += $" The adapter says: {change.Text}";
        }

        if (change.FeedBalance is not null && change.BackendBalance is not null)
        {
            details += $" The feed's balance is {change.FeedBalance.ToLogText()}, the backend's {change.BackendBalance.ToLogText()}.";
        }

        return details;
    }
}
