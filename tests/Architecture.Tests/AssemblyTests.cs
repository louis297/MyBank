using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>SK4 R1 and R2: the code checks read the assembly of every project under src/.</summary>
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
}
