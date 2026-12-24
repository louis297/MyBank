using MyBank.Core.Ledger.Domain;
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
}
