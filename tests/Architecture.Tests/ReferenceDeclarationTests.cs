using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>SK1 R6: a reference is declared in a project file and nowhere else.</summary>
public sealed class ReferenceDeclarationTests
{
    [TestCase("""<ProjectReference Include="Primitives/MyBank.Primitives.csproj" />""", "ProjectReference")]
    [TestCase("""<PackageReference Include="Serilog" />""", "PackageReference")]
    public void A_directory_build_props_under_src_that_holds_a_reference_is_a_failure(string item, string kind)
    {
        using var tree = Full();
        tree.AddFile("src/Directory.Build.props", $"<Project><ItemGroup>{item}</ItemGroup></Project>");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure("src/Directory.Build.props", $"a {kind} item in a shared build file", "ADR 0001 point 44"),
        }));
    }

    [Test]
    public void A_directory_packages_props_that_holds_a_global_package_reference_is_a_failure()
    {
        using var tree = Full();
        tree.AddFile("Directory.Packages.props", """
            <Project>
              <PropertyGroup>
                <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
              </PropertyGroup>
              <ItemGroup>
                <GlobalPackageReference Include="Nerdbank.GitVersioning" Version="3.7.115" />
              </ItemGroup>
            </Project>
            """);

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure("Directory.Packages.props", "a GlobalPackageReference item in a shared build file", "ADR 0001 point 44"),
        }));
    }

    [Test]
    public void A_project_file_under_src_that_holds_an_import_is_a_failure()
    {
        using var tree = Full();
        tree.Project(Src("Channels")).Elements.Add("""<Import Project="../../build/Common.props" />""");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Channels"), "an Import in a project file under src/", "ADR 0001 point 44"),
        }));
    }

    [Test]
    public void A_project_file_under_src_that_holds_a_reference_item_is_a_failure()
    {
        using var tree = Full();
        tree.Project(Src("Channels")).Items.Add("""<Reference Include="System.Data.Odbc" />""");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Channels"), "a Reference item in a project file under src/", "ADR 0001 point 44"),
        }));
    }
}
