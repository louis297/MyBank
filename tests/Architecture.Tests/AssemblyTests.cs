using static MyBank.Architecture.Tests.CaseCode;
using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>
/// SK4 R1 and R2: the code checks read the assembly of every project under src/, and find what it refers to or
/// say that they cannot.
/// </summary>
public sealed class AssemblyTests
{
    [Test]
    public void The_clean_set_has_no_failure()
    {
        using var code = CodeCase.Clean();

        Assert.That(code.Failures(), Is.Empty);
    }

    [Test]
    public void A_project_file_with_no_recorded_assembly_is_a_failure()
    {
        using var code = CodeCase.Clean().AddProjectFile("Payments");

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            new CodeFailure(Src("Payments"), null, "no assembly is recorded for this project", "ADR 0001 point 44"),
        }));
    }

    [Test]
    public void A_recorded_assembly_that_is_not_on_disk_is_a_failure()
    {
        using var code = CodeCase.Clean().AddProjectFile("Payments").RecordWithoutFile("Payments");

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            new CodeFailure(Src("Payments"), null, "its assembly MyBank.Payments.dll is not on disk", "ADR 0001 point 44"),
        }));
    }

    [Test]
    public void A_base_type_of_a_package_is_found_through_the_record_of_packages()
    {
        using var code = PackageClock();

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            new CodeFailure(Src("Core.Ledger"), $"{Ledger}.Fake", "System.TimeProvider", "ADR 0003 point 7"),
        }));
    }

    [Test]
    public void An_assembly_a_check_needs_and_cannot_find_is_a_failure_that_names_it()
    {
        using var code = PackageClock().WithoutPackageAssets();

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            new CodeFailure(Src("Core.Ledger"), $"{Ledger}.Fake", "the assembly Some.Package, which cannot be found", "ADR 0001 point 44"),
        }));
    }

    [Test]
    public void A_type_that_derives_from_a_type_of_ASP_NET_Core_is_not_a_failure()
    {
        using var code = CodeCase.Clean().WithAspNetCore().Add(
            "Channels", File("MyBank.Channels", "public sealed class Endpoint : Microsoft.AspNetCore.Mvc.ControllerBase { }"));

        Assert.That(code.Failures(), Is.Empty);
    }

    private const string Ledger = "MyBank.Core.Ledger";

    /// <summary>A type of Core.Ledger that derives from a type of Some.Package that derives from TimeProvider.</summary>
    private static CodeCase PackageClock() => CodeCase.Clean()
        .Add("Some.Package", "src/Some.Package/PackageClock.cs", "namespace Some.Package;\n\npublic class PackageClock : System.TimeProvider { }\n")
        .Add("Core.Ledger", File(Ledger, "public sealed class Fake : PackageClock { }"));
}
