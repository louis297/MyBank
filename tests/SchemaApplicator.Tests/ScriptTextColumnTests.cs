using MyBank.SchemaApplicator.Tests.Checks;
using static MyBank.SchemaApplicator.Tests.Support.ScriptCase;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>CH2 R12: text is nvarchar, and a char column is char(3) in the binary collation.</summary>
public sealed class ScriptTextColumnTests
{
    private const string AfterAmount = "    Amount decimal(19, 4) NOT NULL,\n";

    [TestCase("varchar(10)", "the type varchar")]
    [TestCase("nchar(3)", "the type nchar")]
    [TestCase("text", "the type text")]
    [TestCase("ntext", "the type ntext")]
    [TestCase("char(2)", "the type char(2), where a char column is char(3)")]
    [TestCase("char(3)", "a char(3) column without the collation Latin1_General_100_BIN2")]
    [TestCase("char(3) COLLATE Latin1_General_100_CI_AS_SC", "a char(3) column without the collation Latin1_General_100_BIN2")]
    public void A_text_column_outside_the_rule_is_a_failure(string type, string found)
    {
        using var scripts = Full().Replace(Ledger, AfterAmount, $"{AfterAmount}    Extra {type} NULL,\n");

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(Ledger, scripts.LineOf(Ledger, "Extra "), found, type.StartsWith("char", StringComparison.Ordinal) ? "ADR 0004 point 12" : "ADR 0002 point 8"),
        }));
    }

    [Test]
    public void A_char_3_column_in_the_binary_collation_and_an_nvarchar_column_are_no_failure()
    {
        using var scripts = Full().Replace(
            Ledger,
            AfterAmount,
            $"{AfterAmount}    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,\n    Note nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,\n");

        Assert.That(scripts.Failures(), Is.Empty);
    }

    [Test]
    public void A_CAST_to_varchar_in_a_check_constraint_is_a_failure()
    {
        using var scripts = Full().Replace(Ledger, "CHECK (Amount <> 0)", "CHECK (CAST(Amount AS varchar(20)) <> N'0')");

        Assert.That(scripts.Failures(), Is.EqualTo(new[]
        {
            new ScriptFailure(Ledger, scripts.LineOf(Ledger, "CAST(Amount"), "the type varchar", "ADR 0002 point 8"),
        }));
    }
}
