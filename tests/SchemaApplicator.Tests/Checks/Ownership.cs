using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>
/// SK2 R35 and R36, ownership and foreign keys. A table belongs to the owner of the script that creates it, and
/// the owners are carried from one script to the next, in the order of their names.
/// </summary>
public sealed class Ownership
{
    private static readonly Dictionary<string, string> SchemaOf = new(StringComparer.Ordinal)
    {
        ["Core.Ledger"] = "core",
        ["Core.Products"] = "core",
        ["Core.Accounts"] = "core",
        ["Core.Interest"] = "core",
        ["Core.Eod"] = "core",
        ["Channels"] = "channels",
        ["Payments"] = "payments",
    };

    private static readonly Dictionary<string, string> RoleOf = new(StringComparer.Ordinal)
    {
        ["Core.Ledger"] = "core_module",
        ["Core.Products"] = "core_module",
        ["Core.Accounts"] = "core_module",
        ["Core.Interest"] = "core_module",
        ["Core.Eod"] = "core_module",
        ["Channels"] = "channels_module",
        ["Payments"] = "payments_module",
    };

    /// <summary>The core projects from the bottom, as they stand on each other (ADR 0001 point 17 and its amendments).</summary>
    private static readonly IReadOnlyList<string> CoreFromTheBottom = ["Core.Ledger", "Core.Products", "Core.Accounts", "Core.Interest", "Core.Eod"];

    /// <summary>The owner of each table and view, by its name with its schema; null when its script named no known owner.</summary>
    private readonly Dictionary<string, string?> _owners = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<ScriptFailure> Run(ParsedScript script, ScriptModel model)
    {
        var failures = new List<ScriptFailure>();
        var owner = script.Owner;
        void Fail(int line, string found, string point) => failures.Add(new ScriptFailure(script.File, line, found, point));

        var isProject = owner is not null && SchemaOf.ContainsKey(owner);
        var ownSchema = isProject ? SchemaOf[owner!] : null;

        foreach (var (statement, line) in model.Creates)
        {
            if (isProject && statement is "CREATE SCHEMA" or "CREATE ROLE")
            {
                Fail(line, $"the statement {statement}; only a script of database creates a schema or a role", Points.Adr0002(16));
            }
            else if (owner == ParsedScript.Database && statement is "CREATE TABLE" or "CREATE VIEW")
            {
                Fail(line, $"the statement {statement}; a script of database creates no table and no view", Points.Adr0002(16));
            }
        }

        if (isProject)
        {
            // Objects that are not tables or views: a sequence, a synonym and what it stands for, a type. A table
            // or a view is checked below, and the table a foreign key points to by R36.
            var checkedElsewhere = model.Tables.Select(use => use.Table)
                .Concat(ForeignKeyTargets(model))
                .Select(name => (name.Shown, name.Line))
                .ToHashSet();
            var others = model.Names.Where(name =>
                name.Schema is not null && !name.IsIn("dbo") && !name.IsIn(ownSchema!)
                && !checkedElsewhere.Contains((name.Shown, name.Line)));
            foreach (var name in others)
            {
                Fail(name.Line, $"the name {name.Shown}; a script of {owner} names objects in {ownSchema} only", Points.Adr0002(16));
            }
        }

        foreach (var use in model.Tables.Where(use => use.Table.Schema is not null && !use.Table.IsIn("dbo")))
        {
            var table = use.Table;
            var key = table.Shown;
            if (isProject && !table.IsIn(ownSchema!))
            {
                Fail(table.Line, $"the name {table.Shown}; a script of {owner} names objects in {ownSchema} only", Points.Adr0002(16));
                _owners.TryAdd(key, owner);
                continue;
            }

            if (use.Kind != TableUseKind.Names)
            {
                _owners.TryAdd(key, owner);
            }
            else if (!_owners.TryGetValue(key, out var tableOwner))
            {
                Fail(table.Line, $"the table {table.Shown}, which no script creates", Points.Adr0002(16));
            }
            else if (owner is not null && tableOwner is not null && !string.Equals(tableOwner, owner, StringComparison.Ordinal))
            {
                Fail(table.Line, $"the table {table.Shown}, which belongs to {tableOwner} and not to {owner}", Points.Adr0001(20));
            }
        }

        if (isProject)
        {
            foreach (var use in model.Security)
            {
                if (use.Schema is { } schema && !string.Equals(schema.Value, ownSchema, StringComparison.OrdinalIgnoreCase))
                {
                    Fail(schema.StartLine, $"the schema {schema.Value}; a script of {owner} names objects in {ownSchema} only", Points.Adr0002(16));
                }

                foreach (var principal in use.Principals.Where(principal => !string.Equals(principal.Value, RoleOf[owner!], StringComparison.OrdinalIgnoreCase)))
                {
                    Fail(principal.StartLine, $"a grant or deny to {principal.Value}; a script of {owner} grants and denies only to {RoleOf[owner!]}", Points.Adr0002(11));
                }
            }
        }

        if (owner is not null)
        {
            failures.AddRange(ForeignKeys(script, model));
        }

        return failures;
    }

    private static IEnumerable<ObjectName> ForeignKeyTargets(ScriptModel model) =>
        model.Definitions
            .SelectMany(elements => elements.Definition.TableConstraints
                .Concat(elements.Definition.ColumnDefinitions.SelectMany(column => column.Constraints)))
            .OfType<ForeignKeyConstraintDefinition>()
            .Select(key => ObjectName.From(key.ReferenceTableName));

    /// <summary>
    /// SK2 R36: a foreign key stays in its table's schema. Inside core it points to a table of the same project or of
    /// one that the project may reference, and so never to a project that stands above its own.
    /// </summary>
    private IEnumerable<ScriptFailure> ForeignKeys(ParsedScript script, ScriptModel model)
    {
        foreach (var (table, definition) in model.Definitions)
        {
            var keys = definition.TableConstraints
                .Concat(definition.ColumnDefinitions.SelectMany(column => column.Constraints))
                .OfType<ForeignKeyConstraintDefinition>();
            foreach (var key in keys)
            {
                var target = ObjectName.From(key.ReferenceTableName);
                if (table.Schema is null || target.Schema is null || target.IsIn("dbo"))
                {
                    continue;
                }

                if (!target.IsIn(table.Schema))
                {
                    yield return new ScriptFailure(
                        script.File, key.StartLine, $"a foreign key from {table.Shown} to {target.Shown}, in another module schema", Points.Adr0002(17));
                    continue;
                }

                var from = _owners.GetValueOrDefault(table.Shown) ?? script.Owner;
                var to = _owners.GetValueOrDefault(target.Shown);
                if (StandsBelow(from, to))
                {
                    yield return new ScriptFailure(
                        script.File, key.StartLine, $"a foreign key from {table.Shown}, of {from}, to {target.Shown}, of {to}", Points.Adr0002(17));
                }
            }
        }
    }

    private static bool StandsBelow(string? from, string? to)
    {
        var order = CoreFromTheBottom.ToList();
        return from is not null && to is not null && order.Contains(from) && order.IndexOf(from) < order.IndexOf(to);
    }
}
