using static MyBank.Architecture.Tests.CaseCode;
using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>CH9 R6: above the hosts, only the adapter holds Fineract's name.</summary>
public sealed class BackendNameTests
{
    private const string Literal = "a literal that holds Fineract's name";
    private const string TypeName = "a type with Fineract's name";

    [TestCase("fineract")]
    [TestCase("Fineract-Platform-TenantId")]
    [TestCase("the FINERACT adapter")]
    public void A_literal_in_Channels_that_holds_the_name_is_a_failure(string text)
    {
        using var code = CodeCase.Clean().Add("Channels", Type("MyBank.Channels", $"public string A() => \"{text}\";"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Failure("Channels", "MyBank.Channels.Case", Literal) }));
    }

    [Test]
    public void A_constant_and_the_argument_of_an_attribute_are_literals_too()
    {
        using var code = CodeCase.Clean().Add(
            "Payments", Type("MyBank.Payments", "public const string A = \"fineract\"; [System.ComponentModel.Description(\"Fineract\")] public void B() { }"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Failure("Payments", "MyBank.Payments.Case", Literal) }));
    }

    [Test]
    public void A_type_with_the_name_and_a_namespace_with_it_are_failures()
    {
        using var code = CodeCase.Clean()
            .Add("Channels", File("MyBank.Channels", "public sealed class FineractThing { }"))
            .Add("Backends.Port", File("MyBank.Backends.Port.Fineract", "public sealed class Thing { }"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Failure("Channels", "MyBank.Channels.FineractThing", TypeName),
            Failure("Backends.Port", "MyBank.Backends.Port.Fineract.Thing", TypeName),
        }));
    }

    [Test]
    public void The_adapter_may_hold_the_name()
    {
        using var code = CodeCase.Clean().Add("Backends.Fineract", Type("MyBank.Backends.Fineract", "public string A() => \"fineract\";"));

        Assert.That(code.Failures(), Is.Empty);
    }

    [TestCase("BankApi")]
    [TestCase("AppHost")]
    public void A_host_and_the_AppHost_compose_and_may_hold_the_name(string project)
    {
        using var code = CodeCase.Clean().Add(project, Type($"MyBank.{project}", "public string A() => \"fineract\";"));

        Assert.That(code.Failures(), Is.Empty);
    }

    private static CodeFailure Failure(string project, string type, string thing) => new(Src(project), type, thing, "ADR 0001 point 9");
}
