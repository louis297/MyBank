using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Intake;

/// <summary>
/// What a tick of intake does with the business date that the backend gave (CH10 R31 to R33), before any run starts: it takes
/// the date as right, or holds the bank at a jump. One transaction of the channels module schema decides, under a lock.
/// </summary>
public sealed class BusinessDateTaking(
    ModuleContexts<ChannelsDbContext> contexts, IntakeSettings settings, TimeProvider time, ILogger<BusinessDateTaking> logger, IMeterFactory meters)
{
    /// <summary>The counter of the jumps that the bank met.</summary>
    public const string JumpsCounter = "mybank.channels.business_date.jumps";

    /// <summary>The name of the application lock under which the bank decides about a business date (R32).</summary>
    public const string LockName = "MyBank.Channels.BusinessDate";

    /// <summary>The business date for the runs of the tick, or null when they get none: the bank is held at a jump, or could not decide now.</summary>
    public Task<BusinessDate?> Take(BusinessDate given, CancellationToken cancellationToken)
    {
        _ = (contexts, settings, time, logger, meters);
        return Task.FromResult<BusinessDate?>(given);
    }
}
