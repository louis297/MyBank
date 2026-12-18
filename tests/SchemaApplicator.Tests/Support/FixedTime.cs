namespace MyBank.SchemaApplicator.Tests.Support;

/// <summary>A clock that always reads one time.</summary>
public sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public static FixedTime Example { get; } = new(new DateTimeOffset(2026, 12, 19, 9, 30, 15, 123, TimeSpan.Zero));

    public DateTimeOffset Now { get; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
