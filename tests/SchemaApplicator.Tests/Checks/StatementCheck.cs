using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>
/// SK2 R33, statements a script does not hold: procedures, functions and triggers; USE, database statements,
/// BACKUP and RESTORE; EXECUTE; transactions; logins, users and role memberships; and the real login names.
/// </summary>
public static class StatementCheck
{
    public static IEnumerable<ScriptFailure> Run(ParsedScript script)
    {
        var visitor = new Visitor(script.File);
        script.Tree!.Accept(visitor);

        foreach (var token in script.Tree.ScriptTokenStream.Where(token => token.Text is not null))
        {
            foreach (var login in Logins.Real.All.Where(login => token.Text.Contains(login, StringComparison.OrdinalIgnoreCase)))
            {
                visitor.Failures.Add(new ScriptFailure(script.File, token.Line, $"the login name {login}", Points.Adr0002(11)));
            }
        }

        return visitor.Failures.OrderBy(failure => failure.Line);
    }

    /// <summary>The statement a node is, when a script may not hold it, and the ADR point it breaks.</summary>
    private static (string Statement, int Point)? Forbidden(TSqlFragment node) => node switch
    {
        CreateProcedureStatement => ("CREATE PROCEDURE", 17),
        AlterProcedureStatement => ("ALTER PROCEDURE", 17),
        CreateOrAlterProcedureStatement => ("CREATE OR ALTER PROCEDURE", 17),
        DropProcedureStatement => ("DROP PROCEDURE", 17),
        CreateFunctionStatement => ("CREATE FUNCTION", 17),
        AlterFunctionStatement => ("ALTER FUNCTION", 17),
        CreateOrAlterFunctionStatement => ("CREATE OR ALTER FUNCTION", 17),
        DropFunctionStatement => ("DROP FUNCTION", 17),
        CreateTriggerStatement => ("CREATE TRIGGER", 17),
        AlterTriggerStatement => ("ALTER TRIGGER", 17),
        CreateOrAlterTriggerStatement => ("CREATE OR ALTER TRIGGER", 17),
        DropTriggerStatement => ("DROP TRIGGER", 17),
        UseStatement => ("USE", 17),
        CreateDatabaseStatement => ("CREATE DATABASE", 17),
        AlterDatabaseStatement => ("ALTER DATABASE", 17),
        AlterDatabaseScopedConfigurationStatement => ("ALTER DATABASE SCOPED CONFIGURATION", 17),
        DropDatabaseStatement => ("DROP DATABASE", 17),
        BackupStatement => ("BACKUP", 17),
        RestoreStatement => ("RESTORE", 17),
        ExecuteStatement => ("EXECUTE", 17),
        ExecuteInsertSource => ("EXECUTE", 17),
        BeginTransactionStatement => ("BEGIN TRANSACTION", 17),
        CommitTransactionStatement => ("COMMIT", 17),
        RollbackTransactionStatement => ("ROLLBACK", 17),
        SaveTransactionStatement => ("SAVE TRANSACTION", 17),
        CreateLoginStatement => ("CREATE LOGIN", 11),
        AlterLoginStatement => ("ALTER LOGIN", 11),
        DropLoginStatement => ("DROP LOGIN", 11),
        CreateUserStatement => ("CREATE USER", 11),
        AlterUserStatement => ("ALTER USER", 11),
        DropUserStatement => ("DROP USER", 11),
        AlterServerRoleStatement { Action: AddMemberAlterRoleAction } => ("ALTER SERVER ROLE ADD MEMBER", 11),
        AlterServerRoleStatement { Action: DropMemberAlterRoleAction } => ("ALTER SERVER ROLE DROP MEMBER", 11),
        AlterRoleStatement { Action: AddMemberAlterRoleAction } => ("ALTER ROLE ADD MEMBER", 11),
        AlterRoleStatement { Action: DropMemberAlterRoleAction } => ("ALTER ROLE DROP MEMBER", 11),
        _ => null,
    };

    private sealed class Visitor(string file) : TSqlFragmentVisitor
    {
        public List<ScriptFailure> Failures { get; } = [];

        public override void Visit(TSqlFragment node)
        {
            if (Forbidden(node) is { } forbidden)
            {
                Failures.Add(new ScriptFailure(file, node.StartLine, $"the statement {forbidden.Statement}", Points.Adr0002(forbidden.Point)));
            }
        }
    }
}
