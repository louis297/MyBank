using MyBank.SchemaApplicator.Tests.Checks;
using static MyBank.SchemaApplicator.Tests.Support.ScriptCase;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R37 and R38: the types a script does not name, and the server's clock.</summary>
public sealed class ScriptTypeAndClockTests
{
    private const string AfterAmount = "    Amount decimal(19, 4) NOT NULL,\n";

    [TestCase("datetime", "ADR 0003 point 8")]
    [TestCase("datetime2", "ADR 0003 point 8")]
    [TestCase("smalldatetime", "ADR 0003 point 8")]
    [TestCase("float", "ADR 0004 point 14")]
    [TestCase("real", "ADR 0004 point 14")]
    [TestCase("money", "ADR 0004 point 14")]
    [TestCase("smallmoney", "ADR 0004 point 14")]
    public void A_column_of_a_type_the_rules_forbid_is_a_failure(string type, string point)
    {
        using var scripts = Full().Replace(Ledger, AfterAmount, $"{AfterAmount}    Extra {type} NULL,\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(Ledger, scripts.LineOf(Ledger, "Extra "), $"the type {type}", point),
        }));
    }

    [Test]
    public void A_CAST_to_float_in_a_check_constraint_is_a_failure()
    {
        using var scripts = Full().Replace(Ledger, "CHECK (Amount <> 0)", "CHECK (CAST(Amount AS float) <> 0)");

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(Ledger, scripts.LineOf(Ledger, "CAST(Amount"), "the type float", "ADR 0004 point 14"),
        }));
    }

    [TestCase("    Created datetimeoffset NOT NULL CONSTRAINT DF_LedgerEntry_Created DEFAULT SYSUTCDATETIME(),\n", "SYSUTCDATETIME")]
    [TestCase("    Age AS DATEDIFF(day, BusinessDate, GETDATE()),\n", "GETDATE")]
    [TestCase("    Created datetimeoffset NOT NULL CONSTRAINT DF_LedgerEntry_Created DEFAULT CURRENT_TIMESTAMP,\n", "CURRENT_TIMESTAMP")]
    public void A_default_or_computed_column_that_reads_the_servers_clock_is_a_failure(string column, string named)
    {
        using var scripts = Full().Replace(Ledger, AfterAmount, AfterAmount + column);

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(Ledger, scripts.LineOf(Ledger, named), $"{named}, which reads the server's clock", "ADR 0003 point 9"),
        }));
    }

    [Test]
    public void An_insert_of_reference_data_with_SYSDATETIMEOFFSET_is_a_failure()
    {
        using var scripts = Full().Append(
            Ledger,
            "INSERT INTO core.LedgerEntry (Id, Reference, BusinessDate, RecordedAt, Amount) VALUES (1, N'R', '2026-12-19', SYSDATETIMEOFFSET(), 1);\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(Ledger, scripts.LineOf(Ledger, "SYSDATETIMEOFFSET"), "SYSDATETIMEOFFSET, which reads the server's clock", "ADR 0003 point 9"),
        }));
    }

    [Test]
    public void A_column_named_GetDateOfBirth_is_not_a_failure()
    {
        using var scripts = Full().Replace(Ledger, AfterAmount, $"{AfterAmount}    GetDateOfBirth date NULL,\n");

        Assert.That(scripts.Failures(), Is.Empty);
    }
}
