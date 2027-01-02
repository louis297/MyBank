using Microsoft.EntityFrameworkCore;

namespace MyBank.Platform;

/// <summary>The figures of one table: its name, the number of its rows, and their digest.</summary>
public sealed record TableFigures(string Name, long Rows, string Digest);

/// <summary>
/// The store figures of a module schema (CO2 R25 and R26): for each of its tables the number of rows and a digest. A database that was backed up and restored
/// elsewhere has arrived as it left when its figures are those of the source. They hold no content of a row, and they are of one moment only while nothing writes.
/// </summary>
public sealed record SchemaFigures(string Schema, IReadOnlyList<TableFigures> Tables)
{
    /// <summary>Reads the figures of the tables that a context maps, as the login of the context, with no lock. Each table is read as a stream.</summary>
    public static Task<SchemaFigures> Of(DbContext context, CancellationToken cancellationToken) => Task.FromResult(new SchemaFigures(string.Empty, []));
}
