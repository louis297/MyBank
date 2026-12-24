using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;

namespace MyBank.Testing;

/// <summary>The first business date that a test database is given (CL1 R30).</summary>
/// <param name="Date">The date.</param>
/// <param name="Mode">The calendar mode.</param>
/// <param name="Clock">The system time of the step, which the real calendar compares the date with. None is the real one.</param>
public sealed record FirstBusinessDate(BusinessDate Date, CalendarMode Mode, TimeProvider? Clock = null)
{
    /// <summary>The name under which the fixture sets it.</summary>
    public const string SetBy = "test-fixture";

    /// <summary>
    /// That of the shared test database of a run. It is years after the system time of any run, which shows that fast-forward
    /// compares no date with a clock.
    /// </summary>
    public static readonly FirstBusinessDate Shared = new(BusinessDate.Of(2030, 1, 1), CalendarMode.FastForward);

    /// <summary>The bank's time zone in the tests.</summary>
    public static readonly BankTimeZone Zone =
        BankTimeZone.TryOf("Pacific/Auckland", out var zone) ? zone : throw new InvalidOperationException("The machine has no rules for Pacific/Auckland.");

    /// <summary>Sets it by the ledger's own step, as the module login: no fixture writes a row of the business date itself.</summary>
    internal async Task SetOn(TestDatabase database)
    {
        var step = new FirstBusinessDateSetting(LedgerStore.Transactions(database.Core), Zone, Clock ?? TimeProvider.System, NullLogger<FirstBusinessDateSetting>.Instance);
        if (await step.Set(Date, Mode, SetBy, CancellationToken.None) is var outcome and not SetFirstBusinessDateOutcome.Set)
        {
            throw new InvalidOperationException($"The first business date {Date} was not set: {outcome}.");
        }
    }
}
