using static MyBank.Architecture.Tests.CaseCode;
using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>SK4 R3: domain code names only the base class library, Primitives, domain code and what the compiler wrote.</summary>
public sealed class DomainCodeTests
{
    private const string LedgerDomain = "MyBank.Core.Ledger.Domain";

    [Test]
    public void A_field_of_a_type_of_its_own_project_that_is_not_domain_code_is_a_failure()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", ModuleType(LedgerDomain, "public LedgerStore? Store;"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Refused("Core.Ledger", $"{LedgerDomain}.Case", "MyBank.Core.Ledger.LedgerStore"),
        }));
    }

    [Test]
    public void A_file_type_of_its_own_project_that_is_not_domain_code_is_a_failure()
    {
        const string source = Usings + """

            namespace MyBank.Core.Ledger.Domain
            {
                public sealed class Case
                {
                    public int A() => new MyBank.Core.Ledger.Helper().Size;
                }
            }

            namespace MyBank.Core.Ledger
            {
                file sealed class Helper
                {
                    public int Size => 1;
                }
            }
            """;
        using var code = CodeCase.Clean().Add("Core.Ledger", source);

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Refused("Core.Ledger", $"{LedgerDomain}.Case", "MyBank.Core.Ledger.Helper"),
        }));
    }

    [Test]
    public void A_call_to_a_static_method_of_another_project_that_is_not_domain_code_is_a_failure()
    {
        using var code = CodeCase.Clean().Add("Core.Accounts", ModuleType(
            "MyBank.Core.Accounts.Domain", "public decimal Sum() => LedgerStore.Numbers(1, 2.0, 3m, 4m);"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Refused("Core.Accounts", "MyBank.Core.Accounts.Domain.Case", "MyBank.Core.Ledger.LedgerStore"),
        }));
    }

    /// <summary>PE3 R1 and PE2 R1: the checks of code read Core.Eod and Core.Interest.</summary>
    [TestCase("Core.Eod", "EodDbContext")]
    [TestCase("Core.Interest", "InterestDbContext")]
    public void Domain_code_of_a_core_project_that_names_its_DbContext_is_a_failure(string project, string context)
    {
        var source = Usings + $$"""

            namespace MyBank.{{project}}.Domain
            {
                public sealed class Case
                {
                    public MyBank.{{project}}.Store.{{context}}? Context;
                }
            }

            namespace MyBank.{{project}}.Store
            {
                public sealed class {{context}}
                {
                }
            }
            """;
        using var code = CodeCase.Clean().Add(project, source);

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Refused(project, $"MyBank.{project}.Domain.Case", $"MyBank.{project}.Store.{context}"),
        }));
    }

    [Test]
    public void A_parameter_of_a_type_of_Platform_is_a_failure()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", ModuleType(LedgerDomain, "public void Send(Outbox outbox) { }"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Refused("Core.Ledger", $"{LedgerDomain}.Case", "MyBank.Platform.Outbox"),
        }));
    }

    [Test]
    public void An_attribute_of_a_package_is_a_failure()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", ModuleFile(LedgerDomain, "[Marker] public sealed class Case { }"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Refused("Core.Ledger", $"{LedgerDomain}.Case", "Some.Package.MarkerAttribute"),
        }));
    }

    [Test]
    public void A_type_of_a_package_as_a_generic_argument_is_a_failure()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", ModuleType(LedgerDomain, "public List<Widget>? Widgets;"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Refused("Core.Ledger", $"{LedgerDomain}.Case", "Some.Package.Widget"),
        }));
    }

    [Test]
    public void A_type_of_a_package_named_only_inside_a_lambda_is_a_failure_of_the_type_the_source_wrote()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", ModuleType(LedgerDomain, "public Func<object> Make() => () => Widget.Make();"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Refused("Core.Ledger", $"{LedgerDomain}.Case", "Some.Package.Widget"),
        }));
    }

    [Test]
    public void A_type_nested_in_a_domain_type_is_domain_code()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", ModuleType(
            LedgerDomain, "public sealed class Inner { public LedgerStore? Store; }"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Refused("Core.Ledger", $"{LedgerDomain}.Case+Inner", "MyBank.Core.Ledger.LedgerStore"),
        }));
    }

    [Test]
    public void A_namespace_below_Domain_is_domain_code()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", ModuleType(
            "MyBank.Core.Ledger.Domain.Postings", "public LedgerStore? Store;"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Refused("Core.Ledger", "MyBank.Core.Ledger.Domain.Postings.Case", "MyBank.Core.Ledger.LedgerStore"),
        }));
    }

    [Test]
    public void A_namespace_with_Domain_in_the_middle_is_domain_code()
    {
        using var code = CodeCase.Clean().Add("Channels", ModuleType("MyBank.Channels.Intake.Domain", "public Outbox? Outbox;"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Refused("Channels", "MyBank.Channels.Intake.Domain.Case", "MyBank.Platform.Outbox"),
        }));
    }

    [TestCase("MyBank.Channels.Domains")]
    [TestCase("MyBank.Channels.DomainEvents")]
    public void A_namespace_segment_that_only_starts_with_Domain_is_not_domain_code(string ns)
    {
        using var code = CodeCase.Clean().Add("Channels", ModuleType(ns, "public Widget? Widget;"));

        Assert.That(code.Failures(), Is.Empty);
    }

    [Test]
    public void A_type_that_is_not_domain_code_may_name_anything_of_the_clean_set()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", ModuleType("MyBank.Core.Ledger", """
            public Widget? Widget;
            public Outbox? Outbox;
            public LedgerStore? Store;
            public Journal? Journal;
            public Amount Amount;
            """));

        Assert.That(code.Failures(), Is.Empty);
    }

    [Test]
    public void Domain_code_may_name_what_the_compiler_wrote_into_its_assembly()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", ModuleType(LedgerDomain, """
            public static int Code(string name) => name switch
            {
                "alpha" => 1, "bravo" => 2, "charlie" => 3, "delta" => 4, "echo" => 5,
                "foxtrot" => 6, "golf" => 7, "hotel" => 8, "india" => 9, _ => 0,
            };

            public static int[] Table() => new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };

            public static object Pair() => new { Name = "a", Value = 1 };
            """));

        Assert.That(code.Failures(), Is.Empty);
    }

    private static CodeFailure Refused(string project, string type, string thing) =>
        new(Src(project), type, thing, "ADR 0001 point 14");
}
