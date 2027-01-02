using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace MyBank.Platform;

/// <summary>The figures of one table: its name, the number of its rows, and their digest.</summary>
public sealed record TableFigures(string Name, long Rows, string Digest);

/// <summary>
/// The store figures of a module schema (CO2 R25 and R26): for each of its tables the number of rows and a digest. A database that was backed up and restored
/// elsewhere has arrived as it left when its figures are those of the source. They hold no content of a row, and they are of one moment only while nothing writes.
/// </summary>
public sealed record SchemaFigures(string Schema, IReadOnlyList<TableFigures> Tables)
{
    /// <summary>How long the read of one table may take.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    /// <summary>Reads the figures of the tables that a context maps, as the login of the context, with no lock. Each table is read as a stream.</summary>
    public static async Task<SchemaFigures> Of(DbContext context, CancellationToken cancellationToken)
    {
        var tables = context.Model.GetEntityTypes()
            .Select(entity => (
                Table: StoreObjectIdentifier.Create(entity, StoreObjectType.Table) ?? throw new InvalidOperationException($"{entity.Name} is mapped to no table."),
                Entity: entity))
            .OrderBy(mapped => mapped.Table.Name, StringComparer.Ordinal)
            .ToList();
        var schema = tables.Select(mapped => mapped.Table.Schema).Distinct().Single() ?? throw new InvalidOperationException("The tables are in no schema of a module.");
        var figures = new List<TableFigures>();
        await context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            foreach (var (table, entity) in tables)
            {
                figures.Add(await Read(context, table, entity, cancellationToken));
            }
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }

        return new SchemaFigures(schema, figures);
    }

    private static async Task<TableFigures> Read(DbContext context, StoreObjectIdentifier table, IEntityType entity, CancellationToken cancellationToken)
    {
        var columns = entity.GetProperties()
            .Select(property => (Name: property.GetColumnName(table)!, Type: property.GetColumnType(table)))
            .OrderBy(column => column.Name, StringComparer.Ordinal)
            .ToList();
        var key = entity.FindPrimaryKey()!.Properties.Select(property => property.GetColumnName(table)!);
        await using var command = context.Database.GetDbConnection().CreateCommand();

        // Every name is the model's own, and none is given by a caller.
        command.CommandText = $"SELECT {List(columns.Select(column => column.Name))} FROM [{table.Schema}].[{table.Name}] ORDER BY {List(key)};";
        command.CommandTimeout = (int)Limit.TotalSeconds;
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken);
        using var digest = new RowDigest();
        while (await reader.ReadAsync(cancellationToken))
        {
            for (var at = 0; at < columns.Count; at++)
            {
                digest.Value(columns[at].Type, await reader.IsDBNullAsync(at, cancellationToken) ? null : reader.GetValue(at));
            }

            digest.EndRow();
        }

        return new TableFigures(table.Name, digest.Rows, digest.End());
    }

    private static string List(IEnumerable<string> columns) => string.Join(", ", columns.Select(column => $"[{column}]"));
}
