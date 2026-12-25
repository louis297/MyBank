using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using MyBank.Platform;

namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>A DbContext to check, and the project that holds it.</summary>
public sealed record ContextUnderTest(Type Type, string Project);

/// <summary>What the model test found wrong: the DbContext, the table, the column, and what the two sides hold.</summary>
public sealed record ModelFailure(string Context, string Table, string? Column, string Found, string AdrPoint)
{
    public override string ToString() => $"{Context}: {Table}{(Column is null ? string.Empty : "." + Column)}: {Found} ({AdrPoint})";
}

/// <summary>
/// CH2 R13: every DbContext of the projects above the hosts, built, against a test database that the carried set
/// built. Each mapped table and column is as the database has it, and is owned by the project of the DbContext.
/// </summary>
public static partial class ModelCheck
{
    /// <summary>The projects above the hosts (ADR 0001 point 5), the same twelve as the architecture test's.</summary>
    public static readonly IReadOnlyList<string> AboveTheHosts =
    [
        "Primitives", "Platform", "Core.Ledger", "Core.Products", "Core.Accounts", "Core.Interest", "Core.Eod", "Backends.Port",
        "Backends.Fineract", "Backends.NewCore", "Payments", "Channels",
    ];

    private const string ModelPoint = "ADR 0002 point 31";
    private const string OwnerPoint = "ADR 0002 point 33";

    /// <summary>The type of each column that the mapping marks (CH2 R7), and the point it keeps.</summary>
    private static readonly Dictionary<string, (ColumnType Type, string Point)> MarkedTypes = new(StringComparer.Ordinal)
    {
        [Columns.CurrencyKind] = (new ColumnType("char", 3, null, null), "ADR 0004 point 12"),
        [Columns.AmountKind] = (new ColumnType("decimal", null, 19, 4), "ADR 0004 point 12"),
        [Columns.UnroundedAmountKind] = (new ColumnType("decimal", null, 23, 8), "ADR 0004 point 19"),
        [Columns.BusinessDateKind] = (new ColumnType("date", null, null, null), "ADR 0003 point 8"),
        [Columns.InstantKind] = (new ColumnType("datetimeoffset", null, null, 7), "ADR 0003 point 8"),
    };

    /// <summary>Every DbContext in the assemblies of the projects above the hosts, found by itself.</summary>
    public static IReadOnlyList<ContextUnderTest> Discover()
    {
        var found = new List<ContextUnderTest>();
        foreach (var project in AboveTheHosts)
        {
            var path = Path.Combine(AppContext.BaseDirectory, $"MyBank.{project}.dll");
            if (!File.Exists(path))
            {
                continue;
            }

            var assembly = Assembly.Load(new AssemblyName($"MyBank.{project}"));
            found.AddRange(TypesOf(assembly)
                .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsSubclassOf(typeof(DbContext)))
                .Select(type => new ContextUnderTest(type, project)));
        }

        return found;
    }

    /// <summary>Checks each context against the database the connection string names, with the owners of the scripts of the folder.</summary>
    public static async Task<IReadOnlyList<ModelFailure>> Run(IEnumerable<ContextUnderTest> contexts, string connectionString, string schemaFolder)
    {
        var owners = Owners(schemaFolder);
        var database = await DatabaseTables.Read(connectionString);
        var failures = new List<ModelFailure>();
        foreach (var context in contexts)
        {
            failures.AddRange(Check(context, connectionString, database, owners));
        }

        return failures;
    }

    private static IEnumerable<ModelFailure> Check(ContextUnderTest under, string connectionString, DatabaseTables database, IReadOnlyDictionary<string, string> owners)
    {
        var name = under.Type.FullName!;
        var model = Model(under.Type, connectionString, out var problem);
        if (model is null)
        {
            yield return new ModelFailure(name, "-", null, $"the test cannot make it: {problem}", ModelPoint);
            yield break;
        }

        foreach (var table in model.Tables)
        {
            var shown = $"{table.Schema}.{table.Name}";
            if (!owners.TryGetValue(shown, out var owner) || owner != under.Project)
            {
                yield return new ModelFailure(name, shown, null, $"the context of {under.Project} maps it, and {(owner is null ? "no script" : owner)} owns it", OwnerPoint);
            }

            if (!database.Columns.TryGetValue(shown, out var columns))
            {
                yield return new ModelFailure(name, shown, null, "the model maps it, and the database has no such table", ModelPoint);
                continue;
            }

            foreach (var column in table.Columns)
            {
                foreach (var failure in CheckColumn(name, shown, column, columns))
                {
                    yield return failure;
                }
            }

            foreach (var lacking in columns.Keys.Where(column => table.FindColumn(column) is null))
            {
                yield return new ModelFailure(name, shown, lacking, "the table has the column, and the model lacks it", ModelPoint);
            }

            var modelKey = table.PrimaryKey?.Columns.Select(column => column.Name).ToList() ?? [];
            var tableKey = database.Keys.TryGetValue(shown, out var key) ? key : [];
            if (!modelKey.SequenceEqual(tableKey, StringComparer.Ordinal))
            {
                yield return new ModelFailure(
                    name, shown, string.Join(", ", modelKey), $"the model's key is ({string.Join(", ", modelKey)}), the primary key is ({string.Join(", ", tableKey)})", ModelPoint);
            }
        }
    }

    private static IEnumerable<ModelFailure> CheckColumn(string name, string table, IColumn column, IReadOnlyDictionary<string, DatabaseColumn> columns)
    {
        if (!columns.TryGetValue(column.Name, out var stored))
        {
            yield return new ModelFailure(name, table, column.Name, "the model maps it, and the table has no such column", ModelPoint);
            yield break;
        }

        var modelType = ColumnType.Parse(column.StoreType);
        if (modelType != stored.Type)
        {
            yield return new ModelFailure(name, table, column.Name, $"the model has {modelType}, the table has {stored.Type}", ModelPoint);
        }

        if (column.IsNullable != stored.IsNullable)
        {
            yield return new ModelFailure(name, table, column.Name, $"the model has {Nullability(column.IsNullable)}, the table has {Nullability(stored.IsNullable)}", ModelPoint);
        }

        var kind = column.PropertyMappings.Select(mapping => mapping.Property.FindAnnotation(Columns.Annotation)?.Value as string).FirstOrDefault(value => value is not null);
        if (kind is not null && MarkedTypes.TryGetValue(kind, out var marked))
        {
            if (stored.Type != marked.Type || modelType != marked.Type)
            {
                yield return new ModelFailure(name, table, column.Name, $"a column of the kind {kind} is {marked.Type}, the model has {modelType} and the table has {stored.Type}", marked.Point);
            }

            if (kind == Columns.CurrencyKind && !string.Equals(stored.Collation, Columns.BinaryCollation, StringComparison.Ordinal))
            {
                yield return new ModelFailure(name, table, column.Name, $"a currency column has the collation {Columns.BinaryCollation}, the table has {stored.Collation ?? "none"}", marked.Point);
            }
        }
    }

    private static string Nullability(bool nullable) => nullable ? "null" : "not null";

    /// <summary>The relational model of the context, built through Platform, or null with the reason it could not be made.</summary>
    private static IRelationalModel? Model(Type type, string connectionString, out string problem)
    {
        problem = string.Empty;
        var optionsType = typeof(DbContextOptions<>).MakeGenericType(type);
        if (type.GetConstructor([optionsType]) is not { } constructor)
        {
            problem = $"it has no public constructor that takes {optionsType.Name}";
            return null;
        }

        try
        {
            var options = typeof(ModuleDatabase).GetMethod(nameof(ModuleDatabase.Options), [typeof(string), typeof(TimeSpan?)])!
                .MakeGenericMethod(type)
                .Invoke(null, [connectionString, null]);
            using var context = (DbContext)constructor.Invoke([options]);
            return context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        }
        catch (Exception error)
        {
            problem = (error is TargetInvocationException { InnerException: { } inner } ? inner : error).Message;
            return null;
        }
    }

    private static IEnumerable<Type> TypesOf(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException partial)
        {
            return partial.Types.OfType<Type>();
        }
    }

    /// <summary>Which project owns each table: the owner of the script that creates it (ADR 0002 point 16).</summary>
    private static IReadOnlyDictionary<string, string> Owners(string schemaFolder)
    {
        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.GetFiles(schemaFolder, "*.sql").Order(StringComparer.Ordinal))
        {
            var script = ParsedScript.Read(path);
            if (script.Tree is null || script.Owner is null)
            {
                continue;
            }

            foreach (var use in ScriptModel.Of(script.Tree).Tables.Where(use => use.Kind == TableUseKind.CreatesTable))
            {
                owners[use.Table.Shown] = script.Owner;
            }
        }

        return owners;
    }

    /// <summary>A column's type as the two sides can be compared: its name, and its length, precision and scale where it has them.</summary>
    private sealed partial record ColumnType(string Name, int? Length, int? Precision, int? Scale)
    {
        private static readonly HashSet<string> WithLength = new(StringComparer.Ordinal) { "char", "varchar", "nchar", "nvarchar", "binary", "varbinary" };
        private static readonly HashSet<string> WithScale = new(StringComparer.Ordinal) { "datetimeoffset", "datetime2", "time" };

        public static ColumnType Parse(string storeType)
        {
            var match = StoreType().Match(storeType.Trim());
            if (!match.Success)
            {
                return new ColumnType(storeType, null, null, null);
            }

            var name = match.Groups["name"].Value.ToLowerInvariant();
            var first = match.Groups["first"].Success ? match.Groups["first"].Value : null;
            var second = match.Groups["second"].Success ? int.Parse(match.Groups["second"].Value, CultureInfo.InvariantCulture) : (int?)null;
            if (WithLength.Contains(name))
            {
                return new ColumnType(name, first is null ? 1 : string.Equals(first, "max", StringComparison.OrdinalIgnoreCase) ? -1 : Number(first), null, null);
            }

            if (name is "decimal" or "numeric")
            {
                return new ColumnType("decimal", null, first is null ? 18 : Number(first), second ?? 0);
            }

            if (WithScale.Contains(name))
            {
                return new ColumnType(name, null, null, first is null ? 7 : Number(first));
            }

            return new ColumnType(name, null, null, null);
        }

        public static ColumnType FromDatabase(string name, int maxLength, int precision, int scale) => name switch
        {
            "nchar" or "nvarchar" => new ColumnType(name, maxLength == -1 ? -1 : maxLength / 2, null, null),
            "char" or "varchar" or "binary" or "varbinary" => new ColumnType(name, maxLength, null, null),
            "decimal" or "numeric" => new ColumnType("decimal", null, precision, scale),
            _ when WithScale.Contains(name) => new ColumnType(name, null, null, scale),
            _ => new ColumnType(name, null, null, null),
        };

        public override string ToString() =>
            Length is { } length ? $"{Name}({(length == -1 ? "max" : length.ToString(CultureInfo.InvariantCulture))})"
            : Precision is { } precision ? $"{Name}({precision},{Scale})"
            : Scale is { } scale ? $"{Name}({scale})"
            : Name;

        private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

        [GeneratedRegex(@"^(?<name>\w+)\s*(\(\s*(?<first>\w+)\s*(,\s*(?<second>\d+)\s*)?\))?$")]
        private static partial Regex StoreType();
    }

    private sealed record DatabaseColumn(ColumnType Type, bool IsNullable, string? Collation);

    /// <summary>The columns and primary keys of every table in the database, by "schema.table".</summary>
    private sealed class DatabaseTables
    {
        public Dictionary<string, Dictionary<string, DatabaseColumn>> Columns { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, List<string>> Keys { get; } = new(StringComparer.OrdinalIgnoreCase);

        public static async Task<DatabaseTables> Read(string connectionString)
        {
            var tables = new DatabaseTables();
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();

            await using (var command = new SqlCommand(
                "SELECT s.name, t.name, c.name, ty.name, c.max_length, c.precision, c.scale, c.is_nullable, c.collation_name " +
                "FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id JOIN sys.schemas s ON s.schema_id = t.schema_id " +
                "JOIN sys.types ty ON ty.user_type_id = c.user_type_id",
                connection))
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    var table = $"{reader.GetString(0)}.{reader.GetString(1)}";
                    var type = ColumnType.FromDatabase(reader.GetString(3), reader.GetInt16(4), reader.GetByte(5), reader.GetByte(6));
                    var column = new DatabaseColumn(type, reader.GetBoolean(7), reader.IsDBNull(8) ? null : reader.GetString(8));
                    if (!tables.Columns.TryGetValue(table, out var columns))
                    {
                        tables.Columns[table] = columns = new Dictionary<string, DatabaseColumn>(StringComparer.Ordinal);
                    }

                    columns[reader.GetString(2)] = column;
                }
            }

            await using (var command = new SqlCommand(
                "SELECT s.name, t.name, c.name FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id " +
                "JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id JOIN sys.tables t ON t.object_id = i.object_id " +
                "JOIN sys.schemas s ON s.schema_id = t.schema_id WHERE i.is_primary_key = 1 ORDER BY s.name, t.name, ic.key_ordinal",
                connection))
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    var table = $"{reader.GetString(0)}.{reader.GetString(1)}";
                    if (!tables.Keys.TryGetValue(table, out var key))
                    {
                        tables.Keys[table] = key = [];
                    }

                    key.Add(reader.GetString(2));
                }
            }

            return tables;
        }
    }
}
