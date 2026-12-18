using System.Text;

namespace MyBank.Architecture.Tests;

/// <summary>
/// A small repository tree made to break a rule (SK roadmap, principle 4). It starts as the full tree of the
/// SK1 spec, a test changes one thing, and the tree is written to a temporary folder and checked there.
/// </summary>
public sealed class CaseTree : IDisposable
{
    private const string AspireVersion = "13.1.0";

    private readonly SortedDictionary<string, ProjectModel> _projects = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, string> _files = new(StringComparer.Ordinal);
    private readonly List<string> _solution = [];
    private readonly List<string> _written = [];

    /// <summary>
    /// The full tree: all fifteen projects of ADR 0001 point 5, each declaring every reference the table allows
    /// it; Architecture.Tests and Testing under tests/; the three shared build files at the root; a solution
    /// that lists every project. The hosts and ServiceDefaults declare an Aspire package, and AppHost also uses
    /// an Aspire SDK.
    /// </summary>
    public static CaseTree Full()
    {
        var tree = new CaseTree();

        foreach (var row in ModuleTable.Rows)
        {
            var project = tree.AddProject(Src(row.ShortName));
            foreach (var target in row.MayReference)
            {
                project.Items.Add(ReferenceTo(target));
            }
        }

        tree.Project(Src("BankApi")).Items.Add(Package("Aspire.Microsoft.Data.SqlClient"));
        tree.Project(Src("BankWorker")).Items.Add(Package("Aspire.Microsoft.Data.SqlClient"));
        tree.Project(Src("ServiceDefaults")).Items.Add(Package("Aspire.Hosting.ServiceDefaults"));
        tree.Project(Src("AppHost")).Items.Add(Package("Aspire.Hosting.SqlServer"));
        tree.Project(Src("AppHost")).Sdk = $"Aspire.AppHost.Sdk/{AspireVersion}";

        var architectureTests = tree.AddProject(TestProject("Architecture.Tests"));
        architectureTests.Items.Add(Package("NUnit"));

        var testing = tree.AddProject(TestProject("Testing"));
        testing.Items.Add(Package("Testcontainers.MsSql"));
        testing.Items.Add("""<ProjectReference Include="../../src/Platform/MyBank.Platform.csproj" />""");

        tree.AddFile("Directory.Build.props", """
            <Project>
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <Nullable>enable</Nullable>
              </PropertyGroup>
            </Project>
            """);
        tree.AddFile("Directory.Build.targets", "<Project />");
        tree.AddFile("Directory.Packages.props", $"""
            <Project>
              <PropertyGroup>
                <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
              </PropertyGroup>
              <ItemGroup>
                <PackageVersion Include="Aspire.Hosting.SqlServer" Version="{AspireVersion}" />
                <PackageVersion Include="NUnit" Version="5.0.0" />
              </ItemGroup>
            </Project>
            """);

        return tree;
    }

    /// <summary>The path of a project under src/, from its short name.</summary>
    public static string Src(string shortName) => $"src/{shortName}/MyBank.{shortName}.csproj";

    /// <summary>The path of a project under tests/, from its name.</summary>
    public static string TestProject(string name) => $"tests/{name}/MyBank.{name}.csproj";

    /// <summary>A ProjectReference item from one project under src/ to another, by short name.</summary>
    public static string ReferenceTo(string shortName) =>
        $"""<ProjectReference Include="../{shortName}/MyBank.{shortName}.csproj" />""";

    /// <summary>A PackageReference item, with no version.</summary>
    public static string Package(string id) => $"""<PackageReference Include="{id}" />""";

    /// <summary>Adds a project file. It is listed in the solution unless told otherwise.</summary>
    public ProjectModel AddProject(string path, bool listInSolution = true)
    {
        var project = new ProjectModel();
        _projects.Add(path, project);
        if (listInSolution)
        {
            ListInSolution(path);
        }

        return project;
    }

    public ProjectModel Project(string path) => _projects[path];

    /// <summary>Adds a reference from one project under src/ to another, by short name.</summary>
    public CaseTree AddReference(string from, string to)
    {
        Project(Src(from)).Items.Add(ReferenceTo(to));
        return this;
    }

    /// <summary>
    /// Gives a project file another name in the same folder. The solution and every reference to it follow.
    /// </summary>
    public CaseTree RenameProjectFile(string path, string newFileName)
    {
        var folder = path[..path.LastIndexOf('/')];
        var oldTail = path[(folder.LastIndexOf('/') + 1)..];
        var newTail = $"{oldTail[..oldTail.IndexOf('/')]}/{newFileName}";
        var newPath = $"{folder}/{newFileName}";

        _projects.Add(newPath, _projects[path]);
        _projects.Remove(path);
        _solution[_solution.IndexOf(path)] = newPath;

        foreach (var project in _projects.Values)
        {
            for (var i = 0; i < project.Items.Count; i++)
            {
                project.Items[i] = project.Items[i].Replace(oldTail, newTail, StringComparison.Ordinal);
            }
        }

        return this;
    }

    /// <summary>Adds or replaces a file that is not a project file of the tree, with its whole text.</summary>
    public CaseTree AddFile(string path, string content)
    {
        _files[path] = content;
        return this;
    }

    public CaseTree ListInSolution(string path)
    {
        _solution.Add(path);
        return this;
    }

    public CaseTree Unlist(string path)
    {
        _solution.Remove(path);
        return this;
    }

    /// <summary>Writes the tree to a new temporary folder and runs every check on it.</summary>
    public IReadOnlyList<Failure> Failures() => ArchitectureChecks.All(Write());

    /// <summary>Writes the tree to a new temporary folder and returns the folder.</summary>
    public string Write()
    {
        var root = Path.Combine(Path.GetTempPath(), "mybank-architecture-" + Guid.NewGuid().ToString("N"));
        _written.Add(root);
        Directory.CreateDirectory(root);

        foreach (var (path, project) in _projects)
        {
            WriteFile(root, path, project.Render());
        }

        foreach (var (path, content) in _files)
        {
            WriteFile(root, path, content);
        }

        var solution = new StringBuilder("<Solution>\n");
        foreach (var path in _solution)
        {
            solution.Append($"  <Project Path=\"{path}\" />\n");
        }

        solution.Append("</Solution>\n");
        WriteFile(root, RepositoryRoot.SolutionFileName, solution.ToString());

        return root;
    }

    public void Dispose()
    {
        foreach (var root in _written)
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static void WriteFile(string root, string path, string content)
    {
        var fullPath = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
    }
}

/// <summary>A project file of a case tree, held as its SDK, its items and any other XML.</summary>
public sealed class ProjectModel
{
    public string Sdk { get; set; } = "Microsoft.NET.Sdk";

    /// <summary>XML items, written inside one ItemGroup.</summary>
    public List<string> Items { get; } = [];

    /// <summary>XML written directly under the Project element.</summary>
    public List<string> Elements { get; } = [];

    public string Render()
    {
        var text = new StringBuilder($"<Project Sdk=\"{Sdk}\">\n");
        if (Items.Count > 0)
        {
            text.Append("  <ItemGroup>\n");
            foreach (var item in Items)
            {
                text.Append("    ").Append(item).Append('\n');
            }

            text.Append("  </ItemGroup>\n");
        }

        foreach (var element in Elements)
        {
            text.Append("  ").Append(element).Append('\n');
        }

        return text.Append("</Project>\n").ToString();
    }
}
