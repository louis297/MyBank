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
/// message is sent to anyone. Beside it, two gauges say at the end of each run how each feed stands (CH7 R29).
/// </summary>
public sealed class FeedAlerts(ILogger<FeedAlerts> logger, IMeterFactory meters)
{
    public const string MeterName = "MyBank.Channels";
    public const string StopsCounter = "mybank.channels.feed.stops";


    /// <summary>The gauge of whether a feed is stopped: 1 or 0.</summary>
    public const string StoppedGauge = "mybank.channels.feed.stopped";

    /// <summary>The gauge of the whole seconds since a feed's last check that agreed.</summary>
    public const string LastAgreedCheckAgeGauge = "mybank.channels.feed.last_agreed_check.age";

    private readonly ILogger<FeedAlerts> _logger = logger;
    private readonly Counter<long> _stops = meters.Create(MeterName).CreateCounter<long>(StopsCounter, description: "Feeds that stopped.");
    private readonly Gauge<long> _stopped = meters.Create(MeterName).CreateGauge<long>(StoppedGauge, description: "Whether a feed is stopped: 1 or 0.");
    private readonly Gauge<long> _age = meters.Create(MeterName).CreateGauge<long>(LastAgreedCheckAgeGauge, unit: "s", description: "How long ago a feed's check last agreed.");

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

    /// <summary>Records how a feed stands at the end of a run (CH7 R29). A feed with no check that agreed has no age.</summary>
    public void Record(AccountNumber account, bool stopped, DateTimeOffset? lastAgreedCheckAt, DateTimeOffset now)
    {
        var feed = new KeyValuePair<string, object?>("account", account.Text);
        _stopped.Record(stopped ? 1 : 0, feed);
        if (lastAgreedCheckAt is { } at)
        {
            _age.Record((long)(now - at).TotalSeconds, feed);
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
