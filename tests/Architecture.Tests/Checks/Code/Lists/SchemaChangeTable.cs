using static MyBank.Architecture.Tests.MemberRule;

namespace MyBank.Architecture.Tests;

/// <summary>
/// The members of EF Core that create or drop a database or apply an EF migration (CH2 R15, ADR 0002 point 22), kept
/// with the test like the lists of SK4 R10. A change is made in the CH2 spec and here in the same change.
/// </summary>
public static class SchemaChangeTable
{
    public static IReadOnlyList<MemberRule> Members { get; } =
    [
        .. Methods("Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade", "EnsureCreated", "EnsureCreatedAsync", "EnsureDeleted", "EnsureDeletedAsync"),
        .. Methods("Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions", "Migrate", "MigrateAsync"),
    ];
}
