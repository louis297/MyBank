using System.Collections.Concurrent;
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
/// message is sent to anyone. A worker has one of these, which remembers what it has told of: it tells once of each stop that it
/// finds, whoever made it, so an alert that was lost with another worker is made up for (CH11 R16). Beside it, two gauges say how each
/// feed stood at the end of its last run (CH7 R29).
/// </summary>
public sealed class FeedAlerts
{
    public const string MeterName = "MyBank.Channels";
    public const string StopsCounter = "mybank.channels.feed.stops";

    /// <summary>The gauge of whether a feed is stopped: 1 or 0.</summary>
    public const string StoppedGauge = "mybank.channels.feed.stopped";

    /// <summary>The gauge of the whole seconds since a feed's last check that agreed.</summary>
    public const string LastAgreedCheckAgeGauge = "mybank.channels.feed.last_agreed_check.age";

    private readonly ILogger<FeedAlerts> _logger;
    private readonly Counter<long> _stops;

    /// <summary>How each feed stood at the end of its last run, by the feed's id. A gauge that is observed has a value for these alone.</summary>
    private readonly ConcurrentDictionary<int, Standing> _standings = new();

    /// <summary>The reason of the stop that this worker has told of, by the feed's id (CH11 R16). It is in no store.</summary>
    private readonly ConcurrentDictionary<int, string> _told = new();

    public FeedAlerts(ILogger<FeedAlerts> logger, IMeterFactory meters)
    {
        _logger = logger;
        var meter = meters.Create(MeterName);
        _stops = meter.CreateCounter<long>(StopsCounter, description: "Feeds that stopped.");
        meter.CreateObservableGauge(StoppedGauge, () => Measure(feed => feed.Stopped ? 1 : 0), description: "Whether a feed is stopped: 1 or 0.");
        meter.CreateObservableGauge(LastAgreedCheckAgeGauge, () => Measure(feed => feed.Age), unit: "s", description: "How long ago a feed's check last agreed.");
    }

    /// <summary>
    /// Raises what a run did to a feed's stop, or found of it: an error for a stop that this worker has not told of, and a warning for
    /// one that it has. The counter goes up only for a feed that was not stopped before.
    /// </summary>
    public void Raise(int feedId, AccountNumber account, StopChange change)
    {
        if (change.After is null)
        {
            _told.TryRemove(feedId, out _);
            if (change.Before is not null)
            {
                _logger.LogInformation("The feed of {Account} started again: its check agreed. It was stopped for {Reason}.", account.Text, change.Before);
            }

            return;
        }

        if (_told.TryGetValue(feedId, out var told) && told == change.After)
        {
            _logger.LogWarning("The feed of {Account} is still stopped, for {Reason}.{Details}", account.Text, change.After, Details(change));
            return;
        }

        _told[feedId] = change.After;
        _logger.LogError("The feed of {Account} is stopped, for {Reason}.{Details}", account.Text, change.After, Details(change));
        if (change.Before is null)
        {
            _stops.Add(1, new KeyValuePair<string, object?>("reason", change.After));
        }
    }

    /// <summary>
    /// Records how a feed stands at the end of a run (CH7 R29): its two gauges have these values until the next run. A feed with no
    /// check that agreed has no age.
    /// </summary>
    public void Record(int feedId, AccountNumber account, bool stopped, DateTimeOffset? lastAgreedCheckAt, DateTimeOffset now) =>
        _standings[feedId] = new Standing(account, stopped, lastAgreedCheckAt is { } at ? (long)(now - at).TotalSeconds : null);

    /// <summary>At a tick, forgets every feed but the live ones: the gauges have no value for a withdrawn feed (CH10 R27).</summary>
    public void Keep(IReadOnlyCollection<int> liveFeeds)
    {
        foreach (var gone in _standings.Keys.Except(liveFeeds))
        {
            _standings.TryRemove(gone, out _);
            _told.TryRemove(gone, out _);
        }
    }

    private IEnumerable<Measurement<long>> Measure(Func<Standing, long?> value) =>
        from feed in _standings.Values
        let measured = value(feed)
        where measured is not null
        select new Measurement<long>(measured.Value, new KeyValuePair<string, object?>("account", feed.Account.Text));

    /// <summary>How a feed stood at the end of a run: the age is in whole seconds.</summary>
    private sealed record Standing(AccountNumber Account, bool Stopped, long? Age);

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
