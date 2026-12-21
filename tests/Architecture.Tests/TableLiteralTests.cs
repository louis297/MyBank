using static MyBank.Architecture.Tests.CaseCode;
using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>CH2 R14: no project names, in a literal, a table that another project owns.</summary>
public sealed class TableLiteralTests
{
    [TestCase("SELECT * FROM channels.StatementEntry")]
    [TestCase("SELECT * FROM [channels].[statemententry]")]
    [TestCase("select 1 from CHANNELS.STATEMENTENTRY where 1 = 1")]
    public void A_literal_in_Payments_that_names_a_table_of_Channels_is_a_failure(string sql)
    {
        using var code = CodeCase.Clean().Add("Payments", Type("MyBank.Payments", $"public string A() => \"{sql}\";"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Named("Payments", "channels.StatementEntry", "Channels") }));
    }

    [Test]
    public void The_name_as_the_argument_of_an_attribute_is_a_failure()
    {
        using var code = CodeCase.Clean().Add(
            "Payments", Type("MyBank.Payments", "[System.ComponentModel.Description(\"channels.Feed\")] public void A() { }"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Named("Payments", "channels.Feed", "Channels") }));
    }

    [Test]
    public void The_same_literal_in_Channels_is_no_failure()
    {
        using var code = CodeCase.Clean().Add("Channels", Type("MyBank.Channels", "public string A() => \"SELECT * FROM channels.StatementEntry\";"));

        Assert.That(code.Failures(), Is.Empty);
    }

    [TestCase("SELECT * FROM channels.StatementEntryArchive")]
    [TestCase("SELECT * FROM mychannels.StatementEntry")]
    [TestCase("SELECT * FROM channels.Statement")]
    public void A_name_that_is_not_the_whole_word_is_no_failure(string sql)
    {
        using var code = CodeCase.Clean().Add("Payments", Type("MyBank.Payments", $"public string A() => \"{sql}\";"));

        Assert.That(code.Failures(), Is.Empty);
    }

    [TestCase("BankApi")]
    [TestCase("Core.Accounts")]
    public void Every_project_is_checked(string project)
    {
        using var code = CodeCase.Clean().Add(project, Type($"MyBank.{project}.Store", "public const string Query = \"DELETE FROM channels.BackendBalanceCheck\";"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            new CodeFailure(Src(project), $"MyBank.{project}.Store.Case", "the table channels.BackendBalanceCheck, owned by Channels", "ADR 0002 point 33"),
        }));
    }

    private static CodeFailure Named(string project, string table, string owner) =>
        new(Src(project), $"MyBank.{project}.Case", $"the table {table}, owned by {owner}", "ADR 0002 point 33");
}
