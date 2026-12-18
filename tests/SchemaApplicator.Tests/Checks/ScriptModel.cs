using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>An object name as a script writes it: its schema, if it gives one, its name, and its line.</summary>
public sealed record ObjectName(string? Schema, string Name, int Line)
{
    public string Shown => Schema is null ? Name : $"{Schema}.{Name}";

    public bool IsIn(string schema) => string.Equals(Schema, schema, StringComparison.OrdinalIgnoreCase);

    public static ObjectName From(SchemaObjectName name) =>
        new(name.SchemaIdentifier?.Value, name.BaseIdentifier.Value, name.StartLine);

    /// <summary>The object a GRANT, DENY or REVOKE names: the last two parts of its name.</summary>
    public static ObjectName From(MultiPartIdentifier name) =>
        name.Identifiers.Count >= 2
            ? new(name.Identifiers[^2].Value, name.Identifiers[^1].Value, name.StartLine)
            : new(null, name.Identifiers[^1].Value, name.StartLine);
}

/// <summary>How a statement uses a table or a view.</summary>
public enum TableUseKind
{
    CreatesTable,
    CreatesView,
    Names,
}

public sealed record TableUse(ObjectName Table, TableUseKind Kind);

/// <summary>A table's columns and constraints, from CREATE TABLE or from ALTER TABLE ... ADD.</summary>
public sealed record TableElements(ObjectName Table, TableDefinition Definition);

/// <summary>A GRANT, DENY or REVOKE: the object or schema it is on, and the principals it names.</summary>
public sealed record SecurityUse(bool IsGrant, ObjectName? Object, Identifier? Schema, IReadOnlyList<Identifier> Principals);

/// <summary>
/// What the checks of names and ownership read from a script: every object name, every use of a table or a
/// view, the columns and constraints of each table, the indexes, the grants and denies, and the schemas and
/// roles created. Data types and EXECUTE are left out: their names are not objects of the script.
/// </summary>
public sealed class ScriptModel : TSqlFragmentVisitor
{
    public List<ObjectName> Names { get; } = [];

    public List<TableUse> Tables { get; } = [];

    public List<TableElements> Definitions { get; } = [];

    public List<CreateIndexStatement> Indexes { get; } = [];

    public List<SecurityUse> Security { get; } = [];

    /// <summary>Statements that create a schema or a role, or a table or a view.</summary>
    public List<(string Statement, int Line)> Creates { get; } = [];

    public static ScriptModel Of(TSqlScript tree)
    {
        var model = new ScriptModel();
        tree.Accept(model);
        return model;
    }

    public override void ExplicitVisit(SqlDataTypeReference node)
    {
    }

    public override void ExplicitVisit(UserDataTypeReference node)
    {
    }

    public override void ExplicitVisit(XmlDataTypeReference node)
    {
    }

    public override void ExplicitVisit(ExecuteStatement node)
    {
    }

    public override void Visit(SchemaObjectName node) => Names.Add(ObjectName.From(node));

    public override void Visit(CreateTableStatement node)
    {
        var table = ObjectName.From(node.SchemaObjectName);
        Tables.Add(new TableUse(table, TableUseKind.CreatesTable));
        Definitions.Add(new TableElements(table, node.Definition));
        Creates.Add(("CREATE TABLE", node.StartLine));
    }

    public override void Visit(CreateViewStatement node)
    {
        Tables.Add(new TableUse(ObjectName.From(node.SchemaObjectName), TableUseKind.CreatesView));
        Creates.Add(("CREATE VIEW", node.StartLine));
    }

    public override void Visit(AlterTableStatement node)
    {
        var table = ObjectName.From(node.SchemaObjectName);
        Tables.Add(new TableUse(table, TableUseKind.Names));
        if (node is AlterTableAddTableElementStatement add)
        {
            Definitions.Add(new TableElements(table, add.Definition));
        }
    }

    public override void Visit(CreateIndexStatement node)
    {
        Tables.Add(new TableUse(ObjectName.From(node.OnName), TableUseKind.Names));
        Indexes.Add(node);
    }

    public override void Visit(NamedTableReference node) =>
        Tables.Add(new TableUse(ObjectName.From(node.SchemaObject), TableUseKind.Names));

    public override void Visit(DropTableStatement node) =>
        Tables.AddRange(node.Objects.Select(name => new TableUse(ObjectName.From(name), TableUseKind.Names)));

    public override void Visit(DropViewStatement node) =>
        Tables.AddRange(node.Objects.Select(name => new TableUse(ObjectName.From(name), TableUseKind.Names)));

    public override void Visit(CreateSchemaStatement node) => Creates.Add(("CREATE SCHEMA", node.StartLine));

    public override void Visit(CreateRoleStatement node) => Creates.Add(("CREATE ROLE", node.StartLine));

    public override void Visit(SecurityStatement node)
    {
        var target = node.SecurityTargetObject;
        ObjectName? onObject = null;
        Identifier? onSchema = null;
        if (target?.ObjectName?.MultiPartIdentifier is { } name)
        {
            if (target.ObjectKind is SecurityObjectKind.NotSpecified or SecurityObjectKind.Object)
            {
                onObject = ObjectName.From(name);
                Names.Add(onObject);
                Tables.Add(new TableUse(onObject, TableUseKind.Names));
            }
            else if (target.ObjectKind == SecurityObjectKind.Schema)
            {
                onSchema = name.Identifiers[^1];
            }
        }

        Security.Add(new SecurityUse(node is GrantStatement, onObject, onSchema, [.. node.Principals.Select(principal => principal.Identifier)]));
    }
}
