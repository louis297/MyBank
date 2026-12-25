using MyBank.SchemaApplicator.Tests.Checks;
using static MyBank.SchemaApplicator.Tests.Support.ScriptCase;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R34 to R36: names, ownership and foreign keys.</summary>
public sealed class ScriptNameAndOwnershipTests
{
    private const string Point11 = "ADR 0002 point 11";
    private const string Point16 = "ADR 0002 point 16";
    private const string Point17 = "ADR 0002 point 17";
    private const string CoreProjects = "ADR 0001 point 20";

    [Test]
    public void A_table_named_without_its_schema_is_a_failure()
    {
        using var scripts = Full().Append(Ledger, "CREATE TABLE Thing (Id int NOT NULL, CONSTRAINT PK_Thing PRIMARY KEY (Id));\n");

        AssertOne(scripts, Ledger, "CREATE TABLE Thing", "the name Thing, which has no schema", Point17);
    }

    [Test]
    public void A_foreign_key_to_a_table_named_without_its_schema_is_a_failure()
    {
        using var scripts = Full().Replace(Accounts, "REFERENCES core.LedgerEntry (Id)", "REFERENCES LedgerEntry (Id)");

        AssertOne(scripts, Accounts, "REFERENCES LedgerEntry", "the name LedgerEntry, which has no schema", Point17);
    }

    [Test]
    public void A_table_in_dbo_is_a_failure()
    {
        using var scripts = Full().Append(Ledger, "CREATE TABLE dbo.Thing (Id int NOT NULL, CONSTRAINT PK_Thing PRIMARY KEY (Id));\n");

        AssertOne(scripts, Ledger, "CREATE TABLE dbo.Thing", "the name dbo.Thing, which is in dbo", Point17);
    }

    [Test]
    public void A_table_named_posting_line_is_a_failure()
    {
        using var scripts = Full().Append(Ledger, "CREATE TABLE core.posting_line (Id int NOT NULL, CONSTRAINT PK_posting_line PRIMARY KEY (Id));\n");

        AssertOne(scripts, Ledger, "CREATE TABLE core.posting_line",
            "the table name posting_line, which does not begin with a capital letter and hold only letters and digits", Point17);
    }

    [Test]
    public void A_column_named_account_id_is_a_failure()
    {
        using var scripts = Full().Replace(Ledger, "    Amount decimal(19, 4) NOT NULL,\n", "    Amount decimal(19, 4) NOT NULL,\n    account_id bigint NULL,\n");

        AssertOne(scripts, Ledger, "account_id",
            "the column name account_id, which does not begin with a capital letter and hold only letters and digits", Point17);
    }

    [Test]
    public void A_primary_key_with_no_name_is_a_failure()
    {
        using var scripts = Full().Replace(Ledger, "CONSTRAINT PK_LedgerEntry PRIMARY KEY (Id)", "PRIMARY KEY (Id)");

        AssertOne(scripts, Ledger, "PRIMARY KEY (Id)", "a primary key with no name", Point17);
    }

    [Test]
    public void A_primary_key_named_PK_Other_is_a_failure()
    {
        using var scripts = Full().Replace(Ledger, "CONSTRAINT PK_LedgerEntry PRIMARY KEY", "CONSTRAINT PK_Other PRIMARY KEY");

        AssertOne(scripts, Ledger, "CONSTRAINT PK_Other", "the primary key PK_Other, which is not named PK_LedgerEntry", Point17);
    }

    [Test]
    public void A_default_with_no_name_is_a_failure()
    {
        using var scripts = Full().Replace(Ledger, "CONSTRAINT DF_LedgerEntry_State DEFAULT", "DEFAULT");

        AssertOne(scripts, Ledger, "DEFAULT N'Open'", "a default with no name", Point17);
    }

    [Test]
    public void A_foreign_key_named_FK_Posting_is_a_failure()
    {
        using var scripts = Full().Replace(Accounts, "CONSTRAINT FK_AccountEntry_LedgerEntry", "CONSTRAINT FK_Posting");

        AssertOne(scripts, Accounts, "CONSTRAINT FK_Posting", "the foreign key FK_Posting, which does not begin with FK_AccountEntry_", Point17);
    }

    [Test]
    public void An_index_named_Index1_is_a_failure()
    {
        using var scripts = Full().Replace(Ledger, "CREATE INDEX IX_LedgerEntry_BusinessDate", "CREATE INDEX Index1");

        AssertOne(scripts, Ledger, "CREATE INDEX Index1", "the index Index1, which does not begin with IX_LedgerEntry_", Point17);
    }

    [Test]
    public void In_a_script_of_Core_Ledger_a_grant_on_the_schema_journal_is_a_failure()
    {
        using var scripts = Full().Append(Ledger, "GRANT SELECT ON dbo.SchemaJournal TO core_module;\n");

        AssertOne(scripts, Ledger, "GRANT SELECT ON dbo.SchemaJournal", "the name dbo.SchemaJournal, which is in dbo", Point17);
    }

    [Test]
    public void A_script_of_Channels_that_creates_a_table_in_payments_is_a_failure()
    {
        using var scripts = Full().Append(Statements, "CREATE TABLE payments.Thing (Id int NOT NULL, CONSTRAINT PK_Thing PRIMARY KEY (Id));\n");

        AssertOne(scripts, Statements, "CREATE TABLE payments.Thing",
            "the name payments.Thing; a script of Channels names objects in channels only", Point16);
    }

    [Test]
    public void A_script_of_Core_Ledger_that_creates_a_sequence_in_payments_is_a_failure()
    {
        using var scripts = Full().Append(Ledger, "CREATE SEQUENCE payments.Numbers AS int START WITH 1;\n");

        AssertOne(scripts, Ledger, "CREATE SEQUENCE payments.Numbers",
            "the name payments.Numbers; a script of Core.Ledger names objects in core only", Point16);
    }

    [Test]
    public void A_script_of_Core_Ledger_with_a_synonym_for_a_table_of_payments_is_a_failure()
    {
        using var scripts = Full().Append(Ledger, "CREATE SYNONYM core.Kinds FOR payments.PaymentKind;\n");

        AssertOne(scripts, Ledger, "CREATE SYNONYM core.Kinds",
            "the name payments.PaymentKind; a script of Core.Ledger names objects in core only", Point16);
    }

    [Test]
    public void A_script_of_Core_Ledger_that_creates_a_schema_is_a_failure()
    {
        using var scripts = Full().Append(Ledger, "GO\nCREATE SCHEMA ledger;\nGO\n");

        AssertOne(scripts, Ledger, "CREATE SCHEMA ledger",
            "the statement CREATE SCHEMA; only a script of database creates a schema or a role", Point16);
    }

    [Test]
    public void A_script_of_Payments_that_creates_a_role_is_a_failure()
    {
        using var scripts = Full().Append(Kinds, "CREATE ROLE payments_reader;\n");

        AssertOne(scripts, Kinds, "CREATE ROLE payments_reader",
            "the statement CREATE ROLE; only a script of database creates a schema or a role", Point16);
    }

    [Test]
    public void A_script_of_database_that_creates_a_table_is_a_failure()
    {
        using var scripts = Full().Append(First, "CREATE TABLE core.Thing (Id int NOT NULL, CONSTRAINT PK_Thing PRIMARY KEY (Id));\n");

        AssertOne(scripts, First, "CREATE TABLE core.Thing",
            "the statement CREATE TABLE; a script of database creates no table and no view", Point16);
    }

    [Test]
    public void A_script_of_Core_Accounts_that_adds_a_column_to_the_table_of_Core_Ledger_is_a_failure()
    {
        using var scripts = Full().Append(Accounts, "GO\nALTER TABLE core.LedgerEntry ADD Note nvarchar(100) NULL;\n");

        AssertOne(scripts, Accounts, "ALTER TABLE core.LedgerEntry", BelongsToTheLedger, CoreProjects);
    }

    [Test]
    public void A_script_of_Core_Accounts_that_inserts_into_the_table_of_Core_Ledger_is_a_failure()
    {
        using var scripts = Full().Append(
            Accounts,
            "GO\nINSERT INTO core.LedgerEntry (Id, Reference, BusinessDate, RecordedAt, Amount) VALUES (1, N'R', '2026-12-19', '2026-12-19T00:00:00+00:00', 1);\n");

        AssertOne(scripts, Accounts, "INSERT INTO core.LedgerEntry", BelongsToTheLedger, CoreProjects);
    }

    [Test]
    public void A_view_of_Core_Accounts_that_reads_the_table_of_Core_Ledger_is_a_failure()
    {
        using var scripts = Full().Append(Accounts, "GO\nCREATE VIEW core.LedgerView\nAS\nSELECT Id FROM core.LedgerEntry;\n");

        AssertOne(scripts, Accounts, "FROM core.LedgerEntry", BelongsToTheLedger, CoreProjects);
    }

    [Test]
    public void A_script_that_alters_a_table_no_script_creates_is_a_failure()
    {
        using var scripts = Full().Append(Ledger, "ALTER TABLE core.Missing ADD Extra int NULL;\n");

        AssertOne(scripts, Ledger, "ALTER TABLE core.Missing", "the table core.Missing, which no script creates", Point16);
    }

    [Test]
    public void A_script_of_Channels_that_grants_on_its_own_table_to_core_module_is_a_failure()
    {
        using var scripts = Full().Append(Statements, "GRANT SELECT ON channels.StatementEntry TO core_module;\n");

        AssertOne(scripts, Statements, "TO core_module",
            "a grant or deny to core_module; a script of Channels grants and denies only to channels_module", Point11);
    }

    [Test]
    public void A_foreign_key_from_the_channels_table_to_the_payments_table_is_a_failure()
    {
        using var scripts = Full().Add(
            "0006_statement_kinds.sql",
            "-- owner: Channels\nALTER TABLE channels.StatementEntry ADD CONSTRAINT FK_StatementEntry_PaymentKind FOREIGN KEY (Text) REFERENCES payments.PaymentKind (Code);\n");

        AssertOne(scripts, "0006_statement_kinds.sql", "CONSTRAINT FK_StatementEntry_PaymentKind",
            "a foreign key from channels.StatementEntry to payments.PaymentKind, in another module schema", Point17);
    }

    [Test]
    public void A_foreign_key_from_the_table_of_Core_Ledger_to_the_table_of_Core_Accounts_is_a_failure()
    {
        using var scripts = Full().Add(
            "0006_ledger_to_accounts.sql",
            "-- owner: Core.Ledger\nALTER TABLE core.LedgerEntry ADD CONSTRAINT FK_LedgerEntry_AccountEntry FOREIGN KEY (Id) REFERENCES core.AccountEntry (Id);\n");

        AssertOne(scripts, "0006_ledger_to_accounts.sql", "CONSTRAINT FK_LedgerEntry_AccountEntry",
            "a foreign key from core.LedgerEntry, of Core.Ledger, to core.AccountEntry, of Core.Accounts", Point17);
    }

    [Test]
    public void The_foreign_key_from_Core_Accounts_to_Core_Ledger_is_not_a_failure()
    {
        using var scripts = Full();

        Assert.That(scripts.Text(Accounts), Does.Contain("REFERENCES core.LedgerEntry"));
        Assert.That(scripts.Failures(), Is.Empty);
    }

    /// <summary>PE1 R2: Core.Products is an owner, with tables in core and the role of core.</summary>
    [Test]
    public void A_script_of_Core_Products_that_creates_a_table_in_core_is_not_a_failure()
    {
        using var scripts = Full().Add(Products, ProductTable + "DENY UPDATE, DELETE ON core.ProductEntry TO core_module;\n");

        Assert.That(scripts.Failures(), Is.Empty);
    }

    [Test]
    public void A_script_of_Core_Products_that_creates_a_table_in_channels_is_a_failure()
    {
        using var scripts = Full().Add(
            Products, "-- owner: Core.Products\nCREATE TABLE channels.ProductEntry (Id bigint NOT NULL, CONSTRAINT PK_ProductEntry PRIMARY KEY (Id));\n");

        AssertOne(scripts, Products, "CREATE TABLE channels.ProductEntry",
            "the name channels.ProductEntry; a script of Core.Products names objects in core only", Point16);
    }

    [Test]
    public void A_script_of_Core_Products_that_denies_a_right_to_channels_module_is_a_failure()
    {
        using var scripts = Full().Add(Products, ProductTable + "DENY DELETE ON core.ProductEntry TO channels_module;\n");

        AssertOne(scripts, Products, "TO channels_module",
            "a grant or deny to channels_module; a script of Core.Products grants and denies only to core_module", Point11);
    }

    /// <summary>PE1 R2: inside core a foreign key points to the same project, or to one that the project may reference.</summary>
    [Test]
    public void A_foreign_key_from_Core_Products_to_Core_Ledger_and_one_from_Core_Accounts_to_Core_Products_are_not_failures()
    {
        using var scripts = Full()
            .Add(Products, ProductTable + ForeignKey("ProductEntry", "LedgerEntry"))
            .Add("0007_account_product.sql", "-- owner: Core.Accounts\n" + ForeignKey("AccountEntry", "ProductEntry"));

        Assert.That(scripts.Failures(), Is.Empty);
    }

    [TestCase("Core.Products", "ProductEntry", "Core.Accounts", "AccountEntry")]
    [TestCase("Core.Ledger", "LedgerEntry", "Core.Products", "ProductEntry")]
    public void A_foreign_key_to_a_project_that_is_built_on_its_own_is_a_failure(string from, string table, string to, string target)
    {
        const string file = "0007_the_wrong_way.sql";
        using var scripts = Full().Add(Products, ProductTable).Add(file, $"-- owner: {from}\n{ForeignKey(table, target)}");

        AssertOne(scripts, file, $"CONSTRAINT FK_{table}_{target}",
            $"a foreign key from core.{table}, of {from}, to core.{target}, of {to}", Point17);
    }

    /// <summary>PE3 R2: Core.Eod is an owner, with tables in core and the role of core.</summary>
    [Test]
    public void A_script_of_Core_Eod_that_creates_a_table_in_core_is_not_a_failure()
    {
        using var scripts = Full().Add(Eod, EodTable + "DENY UPDATE, DELETE ON core.EodEntry TO core_module;\n");

        Assert.That(scripts.Failures(), Is.Empty);
    }

    [Test]
    public void A_script_of_Core_Eod_that_creates_a_table_in_channels_is_a_failure()
    {
        using var scripts = Full().Add(
            Eod, "-- owner: Core.Eod\nCREATE TABLE channels.EodEntry (Id bigint NOT NULL, CONSTRAINT PK_EodEntry PRIMARY KEY (Id));\n");

        AssertOne(scripts, Eod, "CREATE TABLE channels.EodEntry",
            "the name channels.EodEntry; a script of Core.Eod names objects in core only", Point16);
    }

    /// <summary>PE3 R2: Core.Eod stands at the top, so its tables may point to those of every other core project.</summary>
    [Test]
    public void A_foreign_key_from_Core_Eod_to_each_core_project_below_it_is_not_a_failure()
    {
        using var scripts = Full()
            .Add(Products, ProductTable)
            .Add("0007_eod_entries.sql", EodTable + ForeignKey("EodEntry", "LedgerEntry") + ForeignKey("EodEntry", "ProductEntry") + ForeignKey("EodEntry", "AccountEntry"));

        Assert.That(scripts.Failures(), Is.Empty);
    }

    [TestCase("Core.Ledger", "LedgerEntry")]
    [TestCase("Core.Accounts", "AccountEntry")]
    public void A_foreign_key_from_a_core_project_to_Core_Eod_is_a_failure(string from, string table)
    {
        const string file = "0007_the_wrong_way.sql";
        using var scripts = Full().Add(Eod, EodTable).Add(file, $"-- owner: {from}\n{ForeignKey(table, "EodEntry")}");

        AssertOne(scripts, file, $"CONSTRAINT FK_{table}_EodEntry",
            $"a foreign key from core.{table}, of {from}, to core.EodEntry, of Core.Eod", Point17);
    }

    /// <summary>PE2 R5: Core.Interest is an owner, with tables in core and the role of core.</summary>
    [Test]
    public void A_script_of_Core_Interest_that_creates_a_table_in_core_is_not_a_failure()
    {
        using var scripts = Full().Add(Interest, InterestTable + "DENY UPDATE, DELETE ON core.InterestEntry TO core_module;\n");

        Assert.That(scripts.Failures(), Is.Empty);
    }

    [Test]
    public void A_script_of_Core_Interest_that_creates_a_table_in_channels_is_a_failure()
    {
        using var scripts = Full().Add(
            Interest, "-- owner: Core.Interest\nCREATE TABLE channels.InterestEntry (Id bigint NOT NULL, CONSTRAINT PK_InterestEntry PRIMARY KEY (Id));\n");

        AssertOne(scripts, Interest, "CREATE TABLE channels.InterestEntry",
            "the name channels.InterestEntry; a script of Core.Interest names objects in core only", Point16);
    }

    [Test]
    public void A_script_of_Core_Interest_that_denies_a_right_to_channels_module_is_a_failure()
    {
        using var scripts = Full().Add(Interest, InterestTable + "DENY DELETE ON core.InterestEntry TO channels_module;\n");

        AssertOne(scripts, Interest, "TO channels_module",
            "a grant or deny to channels_module; a script of Core.Interest grants and denies only to core_module", Point11);
    }

    /// <summary>PE2 R5: Core.Interest stands above accounts and below EOD.</summary>
    [Test]
    public void A_foreign_key_from_Core_Interest_to_each_core_project_below_it_and_one_from_Core_Eod_to_Core_Interest_are_not_failures()
    {
        using var scripts = Full()
            .Add(Products, ProductTable)
            .Add("0007_interest_entries.sql", InterestTable + ForeignKey("InterestEntry", "LedgerEntry") + ForeignKey("InterestEntry", "ProductEntry") + ForeignKey("InterestEntry", "AccountEntry"))
            .Add("0008_eod_entries.sql", EodTable + ForeignKey("EodEntry", "InterestEntry"));

        Assert.That(scripts.Failures(), Is.Empty);
    }

    [TestCase("Core.Ledger", "LedgerEntry")]
    [TestCase("Core.Accounts", "AccountEntry")]
    public void A_foreign_key_from_a_core_project_below_it_to_Core_Interest_is_a_failure(string from, string table)
    {
        const string file = "0007_the_wrong_way.sql";
        using var scripts = Full().Add(Interest, InterestTable).Add(file, $"-- owner: {from}\n{ForeignKey(table, "InterestEntry")}");

        AssertOne(scripts, file, $"CONSTRAINT FK_{table}_InterestEntry",
            $"a foreign key from core.{table}, of {from}, to core.InterestEntry, of Core.Interest", Point17);
    }

    private const string Interest = "0006_interest_entries.sql";

    private const string InterestTable =
        "-- owner: Core.Interest\nCREATE TABLE core.InterestEntry (Id bigint NOT NULL, CONSTRAINT PK_InterestEntry PRIMARY KEY (Id));\n";

    private const string Eod = "0006_eod_entries.sql";

    private const string EodTable =
        "-- owner: Core.Eod\nCREATE TABLE core.EodEntry (Id bigint NOT NULL, CONSTRAINT PK_EodEntry PRIMARY KEY (Id));\n";

    private const string Products = "0006_product_entries.sql";

    private const string ProductTable =
        "-- owner: Core.Products\nCREATE TABLE core.ProductEntry (Id bigint NOT NULL, CONSTRAINT PK_ProductEntry PRIMARY KEY (Id));\n";

    private static string ForeignKey(string table, string target) =>
        $"ALTER TABLE core.{table} ADD CONSTRAINT FK_{table}_{target} FOREIGN KEY (Id) REFERENCES core.{target} (Id);\n";

    private const string BelongsToTheLedger = "the table core.LedgerEntry, which belongs to Core.Ledger and not to Core.Accounts";

    private static void AssertOne(Support.ScriptCase scripts, string file, string lineHolds, string found, string point)
    {
        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(file, scripts.LineOf(file, lineHolds), found, point),
        }));
    }
}
