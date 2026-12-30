using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>SK1 R7: every ProjectReference under src/ is one the table of ADR 0001 point 5 allows.</summary>
public sealed class AllowedReferenceTests
{
    [Test]
    public void The_full_tree_with_every_reference_of_the_table_has_no_failure()
    {
        using var tree = Full();

        Assert.That(tree.Failures(), Is.Empty);
    }

    [Test]
    public void The_table_has_nineteen_rows_of_which_twelve_are_above_the_hosts()
    {
        var rows = ModuleTable.Rows.Select(row => row.ShortName).ToList();

        Assert.That(rows, Is.Unique);
        Assert.That(rows, Has.Count.EqualTo(19));
        Assert.That(ModuleTable.AboveTheHosts, Is.Unique);
        Assert.That(ModuleTable.AboveTheHosts, Has.Count.EqualTo(12));
        Assert.That(ModuleTable.AboveTheHosts, Is.SubsetOf(rows));
    }

    /// <summary>PE1 R1: products stand below accounts.</summary>
    [Test]
    public void Core_Products_may_reference_the_ledger_and_what_is_below_it_and_Core_Accounts_may_reference_Core_Products()
    {
        Assert.That(ModuleTable.Find("Core.Products")?.MayReference, Is.EquivalentTo(new[] { "Core.Ledger", "Primitives", "Platform" }));
        Assert.That(ModuleTable.Find("Core.Accounts")?.MayReference, Is.EquivalentTo(new[] { "Core.Ledger", "Core.Products", "Primitives", "Platform" }));
    }

    /// <summary>PE2 R1: interest stands above accounts and below EOD, which alone of the core projects may reference it.</summary>
    [Test]
    public void Core_Interest_may_reference_what_is_below_it_and_only_Core_Eod_the_hosts_and_Migration_may_reference_it()
    {
        Assert.That(ModuleTable.Find("Core.Interest")?.MayReference ?? [], Is.EquivalentTo(new[] { "Core.Accounts", "Core.Products", "Core.Ledger", "Primitives", "Platform" }));
        Assert.That(
            ModuleTable.Rows.Where(row => row.MayReference.Contains("Core.Interest")).Select(row => row.ShortName),
            Is.EquivalentTo(new[] { "Core.Eod", "BankApi", "BankWorker", "Migration" }));
    }

    /// <summary>PE3 R1: EOD stands at the top of the new core. It may reference every other core project, and none of them references it.</summary>
    [Test]
    public void Core_Eod_may_reference_every_other_core_project_and_only_the_hosts_and_Migration_may_reference_it()
    {
        Assert.That(ModuleTable.Find("Core.Eod")?.MayReference ?? [], Is.EquivalentTo(new[] { "Core.Interest", "Core.Accounts", "Core.Products", "Core.Ledger", "Primitives", "Platform" }));
        Assert.That(
            ModuleTable.Rows.Where(row => row.MayReference.Contains("Core.Eod")).Select(row => row.ShortName),
            Is.EquivalentTo(new[] { "BankApi", "BankWorker", "Migration" }));
    }

    /// <summary>MG1 R1: the new-core adapter stands above the two core projects that it calls, and only the hosts and Migration may reference it.</summary>
    [Test]
    public void Backends_NewCore_may_reference_the_port_and_two_core_projects_and_only_the_hosts_and_Migration_may_reference_it()
    {
        Assert.That(ModuleTable.Find("Backends.NewCore")?.MayReference, Is.EquivalentTo(new[] { "Backends.Port", "Core.Accounts", "Core.Ledger", "Primitives" }));
        Assert.That(
            ModuleTable.Rows.Where(row => row.MayReference.Contains("Backends.NewCore")).Select(row => row.ShortName),
            Is.EquivalentTo(new[] { "BankApi", "BankWorker", "Migration" }));
    }

    /// <summary>MG4 R2: the extract part may reference Primitives alone, and only the migration tool may reference it.</summary>
    [Test]
    public void Migration_Extract_may_reference_Primitives_and_nothing_else_and_only_Migration_may_reference_it()
    {
        Assert.That(ModuleTable.Find("Migration.Extract")?.MayReference ?? [], Is.EquivalentTo(new[] { "Primitives" }));
        Assert.That(ModuleTable.Rows.Where(row => row.MayReference.Contains("Migration.Extract")).Select(row => row.ShortName), Is.EquivalentTo(new[] { "Migration" }));
    }

    [TestCase("Core.Ledger", "Channels")]
    [TestCase("Core.Ledger", "Core.Accounts")]
    [TestCase("Core.Ledger", "Core.Products")]
    [TestCase("Core.Products", "Core.Accounts")]
    [TestCase("Core.Products", "Channels")]
    [TestCase("Core.Products", "Payments")]
    [TestCase("Core.Products", "Backends.Port")]
    [TestCase("Core.Accounts", "Backends.Port")]
    [TestCase("Core.Ledger", "Core.Eod")]
    [TestCase("Core.Products", "Core.Eod")]
    [TestCase("Core.Accounts", "Core.Eod")]
    [TestCase("Core.Ledger", "Core.Interest")]
    [TestCase("Core.Products", "Core.Interest")]
    [TestCase("Core.Accounts", "Core.Interest")]
    [TestCase("Core.Interest", "Core.Eod")]
    [TestCase("Core.Interest", "Channels")]
    [TestCase("Core.Interest", "Payments")]
    [TestCase("Core.Interest", "Backends.Port")]
    [TestCase("Core.Interest", "Backends.Fineract")]
    [TestCase("Channels", "Core.Interest")]
    [TestCase("Payments", "Core.Interest")]
    [TestCase("Backends.Port", "Core.Interest")]
    [TestCase("Backends.Fineract", "Core.Interest")]
    [TestCase("Core.Eod", "Channels")]
    [TestCase("Core.Eod", "Payments")]
    [TestCase("Core.Eod", "Backends.Port")]
    [TestCase("Core.Eod", "Backends.Fineract")]
    [TestCase("Channels", "Core.Ledger")]
    [TestCase("Channels", "Core.Products")]
    [TestCase("Channels", "Core.Eod")]
    [TestCase("Payments", "Core.Eod")]
    [TestCase("Backends.Port", "Core.Eod")]
    [TestCase("Backends.Fineract", "Core.Eod")]
    [TestCase("Payments", "Channels")]
    [TestCase("Payments", "Backends.Fineract")]
    [TestCase("Backends.Fineract", "Core.Ledger")]
    [TestCase("Backends.NewCore", "Platform")]
    [TestCase("Backends.NewCore", "Core.Products")]
    [TestCase("Backends.NewCore", "Core.Interest")]
    [TestCase("Backends.NewCore", "Core.Eod")]
    [TestCase("Backends.NewCore", "Channels")]
    [TestCase("Backends.NewCore", "Backends.Fineract")]
    [TestCase("Core.Ledger", "Backends.NewCore")]
    [TestCase("Core.Accounts", "Backends.NewCore")]
    [TestCase("Channels", "Backends.NewCore")]
    [TestCase("Payments", "Backends.NewCore")]
    [TestCase("Backends.Port", "Platform")]
    [TestCase("Primitives", "Platform")]
    [TestCase("Migration.Extract", "Core.Ledger")]
    [TestCase("Migration.Extract", "Backends.Fineract")]
    [TestCase("Migration.Extract", "Platform")]
    [TestCase("Migration.Extract", "Migration")]
    [TestCase("BankApi", "Migration.Extract")]
    [TestCase("Backends.Fineract", "Migration.Extract")]
    [TestCase("Channels", "BankApi")]
    [TestCase("BankApi", "BankWorker")]
    [TestCase("SchemaApplicator", "Primitives")]
    [TestCase("ServiceDefaults", "Primitives")]
    [TestCase("AppHost", "BankApi")]
    [TestCase("AppHost", "BankWorker")]
    [TestCase("AppHost", "SchemaApplicator")]
    public void A_reference_the_table_does_not_allow_is_a_failure(string from, string to)
    {
        Assert.That(ModuleTable.Rows.Select(row => row.ShortName), Has.Member(from).And.Member(to), "the table has both projects");
        using var tree = Full();
        tree.AddReference(from, to);

        Assert.That(tree.Failures(), Is.EquivalentTo(new[] { Forbidden(from, to) }));
    }

    [TestCase("Testing")]
    [TestCase("Architecture.Tests")]
    public void A_reference_to_a_project_under_tests_is_a_failure(string testProject)
    {
        var target = TestProject(testProject);
        using var tree = Full();
        tree.Project(Src("Channels")).Items.Add($"""<ProjectReference Include="../../{target}" />""");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Channels"), $"a reference from Channels to {target}, a project under tests/", "ADR 0001 point 46"),
        }));
    }

    [Test]
    public void A_reference_to_a_project_file_that_does_not_exist_is_a_failure()
    {
        using var tree = Full();
        tree.AddReference("Channels", "Ledger");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Channels"), "a reference to src/Ledger/MyBank.Ledger.csproj, which does not exist", "ADR 0001 point 5"),
        }));
    }

    [Test]
    public void A_reference_to_a_project_outside_src_is_a_failure()
    {
        const string target = "tools/Generator/MyBank.Generator.csproj";
        using var tree = Full();
        tree.AddFile(target, """<Project Sdk="Microsoft.NET.Sdk" />""");
        tree.Project(Src("Channels")).Items.Add($"""<ProjectReference Include="../../{target}" />""");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Channels"), $"a reference from Channels to {target}, which is not a project of the table", "ADR 0001 point 5"),
        }));
    }

    [TestCase("""..\Channels\MyBank.Channels.csproj""")]
    [TestCase("../Channels/MyBank.Channels.csproj")]
    public void A_reference_is_read_alike_with_either_separator(string include)
    {
        using var tree = Full();
        tree.Project(Src("Core.Ledger")).Items.Add($"""<ProjectReference Include="{include}" />""");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[] { Forbidden("Core.Ledger", "Channels") }));
    }

    [Test]
    public void Two_references_in_one_include_are_both_read()
    {
        using var tree = Full();
        tree.Project(Src("Core.Ledger")).Items.Add(
            """<ProjectReference Include="../Channels/MyBank.Channels.csproj; ../Payments/MyBank.Payments.csproj" />""");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            Forbidden("Core.Ledger", "Channels"),
            Forbidden("Core.Ledger", "Payments"),
        }));
    }

    [Test]
    public void A_forbidden_reference_under_a_false_condition_is_a_failure()
    {
        using var tree = Full();
        tree.Project(Src("Core.Ledger")).Elements.Add(
            """<ItemGroup Condition="'$(Configuration)' == 'Never'"><ProjectReference Include="../Channels/MyBank.Channels.csproj" /></ItemGroup>""");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[] { Forbidden("Core.Ledger", "Channels") }));
    }

    private static Failure Forbidden(string from, string to) =>
        new(Src(from), $"a reference from {from} to {to}", "ADR 0001 point 5");
}
