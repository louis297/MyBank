using MyBank.SchemaApplicator.Tests.Checks;
using MyBank.SchemaApplicator.Tests.Support;
using static MyBank.SchemaApplicator.Tests.Support.ScriptCase;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R31 to R33: how failures are reported, the files of the folder, and statements a script does not hold.</summary>
public sealed class ScriptFileAndStatementTests
{
    private const string Point11 = "ADR 0002 point 11";
    private const string Point14 = "ADR 0002 point 14";
    private const string Point16 = "ADR 0002 point 16";
    private const string Point17 = "ADR 0002 point 17";

    [Test]
    public void The_real_schema_folder_has_no_failure()
    {
        var failures = ScriptChecks.Run(RepositoryRoot.SchemaFolder);

        Assert.That(failures, Is.Empty, string.Join(Environment.NewLine, failures));
    }

    [Test]
    public void The_full_set_has_no_failure()
    {
        using var full = Full();

        var failures = full.Failures();

        Assert.That(failures, Is.Empty, string.Join(Environment.NewLine, failures));
    }

    [Test]
    public void A_case_with_two_broken_rules_reports_both()
    {
        using var scripts = Full()
            .Replace(Statements, "-- owner: Channels", "-- owner: Reporting")
            .Replace(Kinds, "-- A table with two rows", "USE MyBank;\n-- A table with two rows");

        Assert.That(scripts.Failures(), Is.EquivalentTo(new[]
        {
            UnknownOwner(Statements, "Reporting"),
            new ScriptFailure(Kinds, 2, "the statement USE", Point17),
        }));
    }

    [Test]
    public void A_script_with_a_syntax_error_is_a_failure_that_names_its_line()
    {
        using var scripts = Full().Append(Ledger, "\nCREATE TABLE core.Broken (Id int NOT NULL,,);\n");

        var failures = scripts.Failures();

        Assert.That(failures, Has.Count.EqualTo(1));
        Assert.That(failures[0].File, Is.EqualTo(Ledger));
        Assert.That(failures[0].Line, Is.EqualTo(scripts.LineOf(Ledger, "CREATE TABLE core.Broken")));
        Assert.That(failures[0].Found, Does.StartWith("a syntax error"));
        Assert.That(failures[0].AdrPoint, Is.EqualTo("ADR 0002 point 31"));
    }

    [Test]
    public void A_file_named_0006_extra_sql_is_a_failure()
    {
        using var scripts = Full().Add("0006-extra.sql", "-- owner: Payments\nSELECT 1;\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[] { BadName("0006-extra.sql") }));
    }

    [Test]
    public void Two_scripts_numbered_0003_are_a_failure_that_names_both()
    {
        using var scripts = Full().Add(
            "0003_more_entries.sql",
            "-- owner: Core.Accounts\nCREATE TABLE core.MoreEntry (Id bigint NOT NULL, CONSTRAINT PK_MoreEntry PRIMARY KEY (Id));\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(Accounts, 0, "one of two or more scripts numbered 3", Point14),
            new ScriptFailure("0003_more_entries.sql", 0, "one of two or more scripts numbered 3", Point14),
        }));
    }

    [Test]
    public void No_script_numbered_0004_is_a_failure()
    {
        using var scripts = Full().Remove(Statements);

        Assert.That(scripts.Failures(), Is.EqualTo(new[] { new ScriptFailure(".", 0, "no script is numbered 4", Point14) }));
    }

    [Test]
    public void A_file_notes_txt_in_the_folder_is_a_failure()
    {
        using var scripts = Full().Add("notes.txt", "Some notes.\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[] { BadName("notes.txt") }));
    }

    [Test]
    public void A_subfolder_is_a_failure()
    {
        using var scripts = Full().AddFolder("drafts");

        Assert.That(scripts.Failures(), Is.EqualTo(new[] { new ScriptFailure("drafts/", 0, "a subfolder", Point14) }));
    }

    [Test]
    public void A_script_with_no_owner_line_is_a_failure()
    {
        using var scripts = Full().Replace(Ledger, "-- owner: Core.Ledger\n", string.Empty);

        Assert.That(scripts.Failures(), Is.EqualTo(new[] { NoOwnerLine(Ledger) }));
    }

    [Test]
    public void An_owner_line_on_the_second_line_is_a_failure()
    {
        using var scripts = Full().Replace(Ledger, "-- owner: Core.Ledger\n", "\n-- owner: Core.Ledger\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[] { NoOwnerLine(Ledger) }));
    }

    [TestCase("Reporting")]
    [TestCase("Core.Tax")]
    [TestCase("core.ledger")]
    public void An_owner_that_is_not_in_the_list_is_a_failure(string owner)
    {
        using var scripts = Full().Replace(Ledger, "-- owner: Core.Ledger", $"-- owner: {owner}");

        Assert.That(scripts.Failures(), Is.EqualTo(new[] { UnknownOwner(Ledger, owner) }));
    }

    [TestCase("CREATE PROCEDURE payments.DoIt AS SELECT 1;", "CREATE PROCEDURE")]
    [TestCase("CREATE FUNCTION payments.Twice (@value int) RETURNS int AS BEGIN RETURN @value * 2; END;", "CREATE FUNCTION")]
    [TestCase("CREATE TRIGGER payments.KindAdded ON payments.PaymentKind AFTER INSERT AS SELECT 1;", "CREATE TRIGGER")]
    [TestCase("USE MyBank;", "USE")]
    [TestCase("ALTER DATABASE CURRENT SET RECOVERY FULL;", "ALTER DATABASE")]
    [TestCase("EXEC sp_rename N'payments.PaymentKind.Name', N'Title', N'COLUMN';", "EXECUTE")]
    [TestCase("EXECUTE (N'SELECT 1');", "EXECUTE")]
    [TestCase("INSERT INTO payments.PaymentKind (Code, Name) EXEC (N'SELECT N''A'', N''B''');", "EXECUTE")]
    public void A_statement_a_script_does_not_hold_is_a_failure(string statement, string named)
    {
        using var scripts = Full().Append(Kinds, $"GO\n{statement}\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(Kinds, scripts.LineOf(Kinds, statement), $"the statement {named}", Point17),
        }));
    }

    [Test]
    public void BEGIN_TRANSACTION_with_COMMIT_is_two_failures()
    {
        using var scripts = Full().Append(
            Kinds,
            "BEGIN TRANSACTION;\nINSERT INTO payments.PaymentKind (Code, Name) VALUES (N'RETURN', N'Return');\nCOMMIT;\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(Kinds, scripts.LineOf(Kinds, "BEGIN TRANSACTION"), "the statement BEGIN TRANSACTION", Point17),
            new ScriptFailure(Kinds, scripts.LineOf(Kinds, "COMMIT"), "the statement COMMIT", Point17),
        }));
    }

    [Test]
    public void CREATE_USER_is_a_failure()
    {
        using var scripts = Full().Append(First, "CREATE USER SomeUser WITHOUT LOGIN;\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(First, scripts.LineOf(First, "CREATE USER"), "the statement CREATE USER", Point11),
        }));
    }

    [Test]
    public void ALTER_ROLE_ADD_MEMBER_is_a_failure()
    {
        using var scripts = Full().Append(First, "ALTER ROLE core_module ADD MEMBER SomeUser;\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(First, scripts.LineOf(First, "ALTER ROLE"), "the statement ALTER ROLE ADD MEMBER", Point11),
        }));
    }

    [TestCase("ALTER SERVER ROLE sysadmin ADD MEMBER SomeLogin;", "ALTER SERVER ROLE ADD MEMBER")]
    [TestCase("ALTER SERVER ROLE sysadmin DROP MEMBER SomeLogin;", "ALTER SERVER ROLE DROP MEMBER")]
    public void A_change_to_the_members_of_a_server_role_is_a_failure(string statement, string named)
    {
        using var scripts = Full().Append(First, $"{statement}\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(First, scripts.LineOf(First, "ALTER SERVER ROLE"), $"the statement {named}", Point11),
        }));
    }

    [Test]
    public void A_grant_to_a_real_login_is_a_failure()
    {
        using var scripts = Full().Append(First, "GRANT SELECT ON SCHEMA::core TO mybank_core;\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(First, scripts.LineOf(First, "TO mybank_core"), "the login name mybank_core", Point11),
        }));
    }

    private static ScriptFailure BadName(string file) =>
        new(file, 0, "a file whose name is not of the form NNNN_short_title.sql", Point14);

    private static ScriptFailure NoOwnerLine(string file) =>
        new(file, 1, "no owner line: the first line is not '-- owner: <owner>'", Point16);

    private static ScriptFailure UnknownOwner(string file, string owner) =>
        new(file, 1, $"the owner {owner}, which is not Core.Ledger, Core.Products, Core.Accounts, Core.Interest, Core.Eod, Channels, Payments or database", Point16);
}
