using static MyBank.Architecture.Tests.CaseCode;
using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>SK4 R6: in every project, no literal names a function of the database server's clock as a whole word.</summary>
public sealed class ServerClockLiteralTests
{
    private const string Channels = "MyBank.Channels";

    [TestCase("SELECT GETDATE()", "GETDATE")]
    [TestCase("SELECT GETUTCDATE()", "GETUTCDATE")]
    [TestCase("SELECT SYSDATETIME()", "SYSDATETIME")]
    [TestCase("SELECT SYSUTCDATETIME()", "SYSUTCDATETIME")]
    [TestCase("SELECT SYSDATETIMEOFFSET()", "SYSDATETIMEOFFSET")]
    [TestCase("SELECT CURRENT_TIMESTAMP", "CURRENT_TIMESTAMP")]
    [TestCase("SELECT CURRENT_DATE", "CURRENT_DATE")]
    [TestCase("select sysutcdatetime()", "SYSUTCDATETIME")]
    public void A_literal_that_names_a_function_of_the_server_clock_is_a_failure(string sql, string name)
    {
        using var code = CodeCase.Clean().Add("Channels", Type(Channels, $"public string A() => \"{sql}\";"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { ServerClock("Channels", name) }));
    }

    [TestCase("public const string Query = \"SELECT GETDATE()\";")]
    [TestCase("[System.ComponentModel.Description(\"SELECT GETDATE()\")] public void A() { }")]
    [TestCase("public string A(int accountId) => $\"SELECT Id FROM core.Posting WHERE AccountId = {accountId} AND At < GETDATE()\";")]
    [TestCase("public string A() => \"SELECT GET\" + \"DATE()\";")]
    public void Every_form_of_literal_is_read(string members)
    {
        using var code = CodeCase.Clean().Add("Channels", Type(Channels, members));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { ServerClock("Channels", "GETDATE") }));
    }

    [TestCase("[assembly: System.Reflection.AssemblyMetadata(\"query\", \"SELECT GETDATE()\")]")]
    [TestCase("[module: System.ComponentModel.Description(\"SELECT GETDATE()\")]")]
    public void A_literal_in_an_attribute_of_the_assembly_or_its_module_is_a_failure_of_the_assembly(string attribute)
    {
        using var code = CodeCase.Clean().Add("Channels", $"{Usings}\n\n{attribute}\n");

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            new CodeFailure(Src("Channels"), "the assembly", "GETDATE", "ADR 0003 point 9"),
        }));
    }

    [TestCase("SchemaApplicator")]
    [TestCase("BankApi")]
    [TestCase("Primitives")]
    public void Every_project_is_checked(string project)
    {
        using var code = CodeCase.Clean().Add(project, Type($"MyBank.{project}", "public string A() => \"SELECT GETDATE()\";"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { ServerClock(project, "GETDATE") }));
    }

    [Test]
    public void A_literal_with_two_names_is_two_failures()
    {
        using var code = CodeCase.Clean().Add("Channels", Type(Channels, "public string A() => \"SELECT GETDATE(), SYSDATETIME()\";"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            ServerClock("Channels", "GETDATE"),
            ServerClock("Channels", "SYSDATETIME"),
        }));
    }

    [TestCase("GetDateOfBirth")]
    [TestCase("LastGetDate")]
    [TestCase("SYSDATETIMES")]
    [TestCase("@current_date")]
    [TestCase("@GETDATE")]
    public void A_name_inside_a_longer_word_or_a_parameter_is_not_a_failure(string text)
    {
        using var code = CodeCase.Clean().Add("Channels", Type(Channels, $"public string A() => \"SELECT {text} FROM core.Posting\";"));

        Assert.That(code.Failures(), Is.Empty);
    }

    [Test]
    public void A_comment_is_not_a_literal()
    {
        using var code = CodeCase.Clean().Add("Channels", Type(Channels, "public string A() => \"SELECT 1\"; // GETDATE()"));

        Assert.That(code.Failures(), Is.Empty);
    }

    private static CodeFailure ServerClock(string project, string name) =>
        new(Src(project), $"MyBank.{project}.Case", name, "ADR 0003 point 9");
}
