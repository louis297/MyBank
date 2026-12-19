using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>
/// SK1 R8: Primitives declares no package. An Aspire package or SDK appears only in AppHost and ServiceDefaults.
/// </summary>
public sealed class PackageTests
{
    [TestCase("Serilog")]
    [TestCase("Microsoft.Extensions.Logging.Abstractions")]
    public void A_package_in_primitives_is_a_failure(string package)
    {
        using var tree = Full();
        tree.Project(Src("Primitives")).Items.Add(Package(package));

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Primitives"), $"the package {package} in Primitives", "ADR 0001 point 11"),
        }));
    }

    [Test]
    public void An_aspire_package_in_a_module_is_a_failure()
    {
        using var tree = Full();
        tree.Project(Src("Channels")).Items.Add(Package("Aspire.Microsoft.Data.SqlClient"));

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Channels"), "the Aspire package Aspire.Microsoft.Data.SqlClient", "ADR 0001 point 43"),
        }));
    }

    [Test]
    public void An_aspire_package_in_a_test_project_is_a_failure()
    {
        using var tree = Full();
        tree.Project(TestProject("Testing")).Items.Add(Package("Aspire.Hosting.Testing"));

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(TestProject("Testing"), "the Aspire package Aspire.Hosting.Testing", "ADR 0001 point 43"),
        }));
    }

    [TestCase("BankApi")]
    [TestCase("BankWorker")]
    public void An_aspire_package_in_a_host_is_a_failure(string host)
    {
        using var tree = Full();
        tree.Project(Src(host)).Items.Add(Package("Aspire.Microsoft.Data.SqlClient"));

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src(host), "the Aspire package Aspire.Microsoft.Data.SqlClient", "ADR 0001 point 43"),
        }));
    }

    [TestCase("ServiceDefaults")]
    [TestCase("AppHost")]
    public void An_aspire_package_in_a_project_that_may_use_aspire_is_not_a_failure(string project)
    {
        using var tree = Full();
        tree.Project(Src(project)).Items.Add(Package("Aspire.Microsoft.Data.SqlClient"));

        Assert.That(tree.Failures(), Is.Empty);
    }

    [Test]
    public void A_package_that_is_not_aspire_in_a_module_is_not_a_failure()
    {
        using var tree = Full();
        tree.Project(Src("Channels")).Items.Add(Package("Microsoft.Data.SqlClient"));

        Assert.That(tree.Failures(), Is.Empty);
    }

    [Test]
    public void A_module_with_an_aspire_sdk_is_a_failure()
    {
        using var tree = Full();
        tree.Project(Src("Payments")).Sdk = "Aspire.AppHost.Sdk/13.1.0";

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Payments"), "the Aspire SDK Aspire.AppHost.Sdk", "ADR 0001 point 43"),
        }));
    }

    [Test]
    public void A_module_with_an_aspire_sdk_in_a_list_of_sdks_is_a_failure()
    {
        using var tree = Full();
        tree.Project(Src("Payments")).Sdk = "Microsoft.NET.Sdk; Aspire.AppHost.Sdk/13.1.0";

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Payments"), "the Aspire SDK Aspire.AppHost.Sdk", "ADR 0001 point 43"),
        }));
    }

    [Test]
    public void A_module_with_an_aspire_sdk_element_is_a_failure()
    {
        using var tree = Full();
        tree.Project(Src("Payments")).Elements.Add("""<Sdk Name="Aspire.AppHost.Sdk" Version="13.1.0" />""");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Payments"), "the Aspire SDK Aspire.AppHost.Sdk", "ADR 0001 point 43"),
        }));
    }
}
