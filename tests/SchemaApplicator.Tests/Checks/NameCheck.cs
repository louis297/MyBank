using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>
/// SK2 R34, names: every object is named with its schema and none is in dbo, but for a grant on
/// dbo.SchemaJournal in a script of database; table, view and column names; and the names of constraints and
/// indexes.
/// </summary>
public static partial class NameCheck
{
    private const string Journal = "SchemaJournal";

    public static IEnumerable<ScriptFailure> Run(ParsedScript script, ScriptModel model)
    {
        var failures = new List<ScriptFailure>();
        void Fail(int line, string found) => failures.Add(new ScriptFailure(script.File, line, found, Points.Adr0002(17)));

        var journalGrants = model.Security
            .Where(use => use.IsGrant && script.Owner == ParsedScript.Database && use.Object is { } on && on.IsIn("dbo")
                          && string.Equals(on.Name, Journal, StringComparison.OrdinalIgnoreCase))
            .Select(use => use.Object!)
            .ToHashSet();

        foreach (var name in model.Names)
        {
            if (name.Schema is null)
            {
                Fail(name.Line, $"the name {name.Shown}, which has no schema");
            }
            else if (name.IsIn("dbo") && !journalGrants.Contains(name))
            {
                Fail(name.Line, $"the name {name.Shown}, which is in dbo");
            }
        }

        foreach (var use in model.Tables.Where(use => use.Kind != TableUseKind.Names && !Pascal(use.Table.Name)))
        {
            var kind = use.Kind == TableUseKind.CreatesTable ? "table" : "view";
            Fail(use.Table.Line, $"the {kind} name {use.Table.Name}, which does not begin with a capital letter and hold only letters and digits");
        }

        foreach (var (table, definition) in model.Definitions)
        {
            foreach (var column in definition.ColumnDefinitions)
            {
                if (!Pascal(column.ColumnIdentifier.Value))
                {
                    Fail(column.StartLine, $"the column name {column.ColumnIdentifier.Value}, which does not begin with a capital letter and hold only letters and digits");
                }

                var constraints = column.Constraints.Where(constraint => constraint is not NullableConstraintDefinition)
                    .Append<ConstraintDefinition?>(column.DefaultConstraint)
                    .OfType<ConstraintDefinition>();
                foreach (var constraint in constraints)
                {
                    CheckConstraint(table, constraint, Fail);
                }

                if (column.Index is { } index)
                {
                    CheckIndex(table, index.Name, index.StartLine, Fail);
                }
            }

            foreach (var constraint in definition.TableConstraints)
            {
                CheckConstraint(table, constraint, Fail);
            }

            foreach (var index in definition.Indexes)
            {
                CheckIndex(table, index.Name, index.StartLine, Fail);
            }
        }

        foreach (var index in model.Indexes)
        {
            CheckIndex(ObjectName.From(index.OnName), index.Name, index.StartLine, Fail);
        }

        return failures;
    }

    private static void CheckConstraint(ObjectName table, ConstraintDefinition constraint, Action<int, string> fail)
    {
        var (kind, prefix) = constraint switch
        {
            UniqueConstraintDefinition { IsPrimaryKey: true } => ("primary key", "PK_"),
            UniqueConstraintDefinition => ("unique constraint", "UQ_"),
            CheckConstraintDefinition => ("check", "CK_"),
            DefaultConstraintDefinition => ("default", "DF_"),
            ForeignKeyConstraintDefinition => ("foreign key", "FK_"),
            _ => ("constraint", string.Empty),
        };

        var name = constraint.ConstraintIdentifier?.Value;
        if (name is null)
        {
            fail(constraint.StartLine, $"a {kind} with no name");
        }
        else if (prefix == "PK_")
        {
            if (!string.Equals(name, $"PK_{table.Name}", StringComparison.Ordinal))
            {
                fail(constraint.StartLine, $"the primary key {name}, which is not named PK_{table.Name}");
            }
        }
        else if (prefix.Length > 0 && !Begins(name, $"{prefix}{table.Name}_"))
        {
            fail(constraint.StartLine, $"the {kind} {name}, which does not begin with {prefix}{table.Name}_");
        }
    }

    private static void CheckIndex(ObjectName table, Identifier? name, int line, Action<int, string> fail)
    {
        if (name is null)
        {
            fail(line, "an index with no name");
        }
        else if (!Begins(name.Value, $"IX_{table.Name}_"))
        {
            fail(line, $"the index {name.Value}, which does not begin with IX_{table.Name}_");
        }
    }

    /// <summary>True when a name begins with a prefix and then says what it covers.</summary>
    private static bool Begins(string name, string prefix) =>
        name.Length > prefix.Length && name.StartsWith(prefix, StringComparison.Ordinal);

    private static bool Pascal(string name) => PascalName().IsMatch(name);

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*$", RegexOptions.CultureInvariant)]
    private static partial Regex PascalName();
}
