using static MyBank.Architecture.Tests.MemberRule;

namespace MyBank.Architecture.Tests;

/// <summary>
/// The table "The clock" of SK4 R5, kept with the test (ADR 0003 point 7). A change is made in the SK4 spec and
/// here in the same change (SK4 R10).
/// </summary>
public static class ClockTable
{
    private const string DateTime = "System.DateTime";
    private const string DateTimeOffset = "System.DateTimeOffset";
    private const string TimeProvider = "System.TimeProvider";
    private const string TimeZoneInfo = "System.TimeZoneInfo";
    private const string Task = "System.Threading.Tasks.Task";
    private const string TaskOfResult = "System.Threading.Tasks.Task`1";
    private const string CancellationTokenSource = "System.Threading.CancellationTokenSource";
    private const string Int32 = "System.Int32";
    private const string TimeSpan = "System.TimeSpan";

    /// <summary>No type of a project R5 checks derives from this type.</summary>
    public const string TimeProviderType = TimeProvider;

    /// <summary>Types refused whole: wherever code names them, and any member of them.</summary>
    public static IReadOnlyList<string> WholeTypes { get; } =
    [
        "System.Diagnostics.Stopwatch", // Reads the operating system's clock
        "System.TimeZone",              // Uses the machine's time zone
        "System.Threading.Timer",       // A timer on the operating system's clock
        "System.Timers.Timer",          // The same
    ];

    public static IReadOnlyList<MemberRule> Members { get; } =
    [
        // Reads the operating system's clock.
        Property(DateTime, "Now"),
        Property(DateTime, "UtcNow"),
        Property(DateTime, "Today"),
        Property(DateTimeOffset, "Now"),
        Property(DateTimeOffset, "UtcNow"),
        Property(TimeProvider, "System"),
        Property("System.Environment", "TickCount"),
        Property("System.Environment", "TickCount64"),

        // Uses the machine's time zone.
        Property(TimeZoneInfo, "Local"),
        Method(TimeZoneInfo, "ConvertTimeToUtc").WithParameters(DateTime),
        Method(TimeZoneInfo, "ConvertTime").WithParameters(DateTime, TimeZoneInfo),
        Method(DateTime, "ToLocalTime"),
        Method(DateTime, "ToUniversalTime"),
        Method(DateTimeOffset, "ToLocalTime"),
        Property(DateTimeOffset, "LocalDateTime"),
        Constructor(DateTimeOffset).WithParameters(DateTime),
        ImplicitConversion(DateTimeOffset).WithParameters(DateTime),
        Method(TimeProvider, "GetLocalNow"),
        Property(TimeProvider, "LocalTimeZone"),

        // A delay or a time-out on the operating system's clock.
        .. new[] { Task, TaskOfResult }
            .SelectMany(type => Methods(type, "Delay", "Wait", "WaitAsync", "WaitAll", "WaitAny"))
            .Select(rule => rule.TakingAnyOf(Int32, TimeSpan).NotTaking(TimeProvider)),
        Method("System.Threading.Thread", "Sleep"),
        Constructor(CancellationTokenSource).TakingAnyOf(Int32, TimeSpan).NotTaking(TimeProvider),
        Method(CancellationTokenSource, "CancelAfter"),

        // A timer on the operating system's clock.
        Constructor("System.Threading.PeriodicTimer").NotTaking(TimeProvider),
    ];
}
