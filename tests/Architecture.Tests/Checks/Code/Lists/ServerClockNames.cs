namespace MyBank.Architecture.Tests;

/// <summary>
/// The names of SK4 R6: the functions of the database server's clock (ADR 0003 point 9). This is the list of
/// SK2 R38, which SchemaApplicator.Tests keeps for schema scripts; a change to one list is a change to the other,
/// in the same change (SK4 R10).
/// </summary>
public static class ServerClockNames
{
    public static IReadOnlyList<string> Names { get; } =
    [
        "GETDATE", "GETUTCDATE", "SYSDATETIME", "SYSUTCDATETIME", "SYSDATETIMEOFFSET", "CURRENT_TIMESTAMP", "CURRENT_DATE",
    ];
}
