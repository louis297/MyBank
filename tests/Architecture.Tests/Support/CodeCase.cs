namespace MyBank.Architecture.Tests;

/// <summary>
/// A case for the code checks (SK4, "Cases"): the clean set, plus what a test adds to it. It is compiled into a
/// temporary folder that also holds a project file under src/ for each project, and the record of where each
/// project's assembly is. Only the assemblies the case changes are compiled again; the others are the clean
/// set's, compiled once for the whole run.
/// </summary>
public sealed class CodeCase : IDisposable
{
    private static readonly Lazy<CleanBuild> CleanAssemblies = new(CleanBuild.Compile);

    private readonly Dictionary<string, List<(string Path, string Text)>> _added = new(StringComparer.Ordinal);
    private readonly List<string> _addedOrder = [];
    private readonly List<string> _projectFilesOnly = [];
    private readonly HashSet<string> _recordedWithoutFile = new(StringComparer.Ordinal);
    private readonly List<string> _written = [];
    private bool _withSymbols = true;
    private bool _withPackageAssets = true;
    private bool _withAspNetCore;

    private CodeCase()
    {
    }

    /// <summary>The clean set, with nothing added.</summary>
    public static CodeCase Clean() => new();

    /// <summary>Adds a source file to a project, at src/&lt;project&gt;/Case.cs.</summary>
    public CodeCase Add(string project, string source) => Add(project, $"src/{project}/Case.cs", source);

    /// <summary>
    /// Adds a source file to a project, at <paramref name="path"/> from the case's root. A project the clean set
    /// does not have is created.
    /// </summary>
    public CodeCase Add(string project, string path, string source)
    {
        if (!_added.TryGetValue(project, out var sources))
        {
            sources = [];
            _added.Add(project, sources);
            _addedOrder.Add(project);
        }

        sources.Add((path, source));
        return this;
    }

    /// <summary>The projects the case changes are compiled with no symbols beside their assemblies.</summary>
    public CodeCase WithoutSymbols()
    {
        _withSymbols = false;
        return this;
    }

    /// <summary>
    /// No project of the case has a record of its packages (obj/project.assets.json), so the assemblies that stand
    /// for packages cannot be found through one.
    /// </summary>
    public CodeCase WithoutPackageAssets()
    {
        _withPackageAssets = false;
        return this;
    }

    /// <summary>The projects the case changes are compiled against the shared framework of ASP.NET Core as well.</summary>
    public CodeCase WithAspNetCore()
    {
        _withAspNetCore = true;
        return this;
    }

    /// <summary>Writes a project file under src/ for which nothing is compiled and no assembly is recorded.</summary>
    public CodeCase AddProjectFile(string project)
    {
        _projectFilesOnly.Add(project);
        return this;
    }

    /// <summary>Records an assembly for the project at a path where no file is.</summary>
    public CodeCase RecordWithoutFile(string project)
    {
        _recordedWithoutFile.Add(project);
        return this;
    }

    /// <summary>
    /// Compiles the case into a new temporary folder. Returns the folder, which stands for the repository root,
    /// and the record of each project's assembly.
    /// </summary>
    public (string Root, IReadOnlyDictionary<string, string> Record) Build()
    {
        var root = Path.Combine(Path.GetTempPath(), "mybank-code-" + Guid.NewGuid().ToString("N"));
        _written.Add(root);
        Directory.CreateDirectory(root);

        var clean = CleanAssemblies.Value;
        var assemblies = CleanSet.Assemblies
            .Concat(_addedOrder
                .Where(name => CleanSet.Assemblies.All(assembly => assembly.Name != name))
                .Select(name => new CaseAssembly(name, IsProject: true, [])))
            .ToList();

        var compiled = new List<string>();
        var assemblyPaths = new Dictionary<string, string>(StringComparer.Ordinal);
        var record = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var assembly in assemblies)
        {
            string path;
            if (_added.TryGetValue(assembly.Name, out var added))
            {
                var sources = assembly.Sources.Concat(added)
                    .Select(source => new CaseSource(Path.Combine(root, source.Path), source.Text));
                var references = _withAspNetCore
                    ? compiled.Concat(CaseCompiler.ManagedAssemblies(SharedFrameworks.Folder("Microsoft.AspNetCore.App")))
                    : compiled;
                path = CaseCompiler.Compile(
                    assembly.AssemblyName, sources, references, Path.Combine(root, "bin", assembly.AssemblyName), _withSymbols);
            }
            else
            {
                path = clean.Paths[assembly.Name];
            }

            compiled.Add(path);
            assemblyPaths[assembly.Name] = path;
            if (assembly.IsProject)
            {
                WriteProjectFile(root, assembly.Name);
                record[CaseTree.Src(assembly.Name)] = path;
            }
        }

        foreach (var project in _projectFilesOnly)
        {
            WriteProjectFile(root, project);
        }

        // The real schema scripts, from which CH2 R14 reads who owns each table.
        var schema = Path.Combine(root, "database", "schema");
        Directory.CreateDirectory(schema);
        foreach (var script in Directory.GetFiles(Path.Combine(RepositoryRoot.Find(), "database", "schema"), "*.sql"))
        {
            File.Copy(script, Path.Combine(schema, Path.GetFileName(script)));
        }

        if (_withPackageAssets)
        {
            var packages = assemblies.Where(assembly => !assembly.IsProject).Select(assembly => assemblyPaths[assembly.Name]).ToList();
            foreach (var project in assemblies.Where(assembly => assembly.IsProject))
            {
                WritePackageAssets(root, project.Name, packages);
            }
        }

        foreach (var project in _recordedWithoutFile)
        {
            record[CaseTree.Src(project)] = Path.Combine(root, "bin", "missing", $"MyBank.{project}.dll");
        }

        return (root, record);
    }

    /// <summary>Compiles the case and runs every code check on it. Failures come without source file and line.</summary>
    public IReadOnlyList<CodeFailure> Failures() => FailuresWithPlaces().Select(failure => failure.WithoutPlace()).ToList();

    /// <summary>Compiles the case and runs every code check on it.</summary>
    public IReadOnlyList<CodeFailure> FailuresWithPlaces()
    {
        var (root, record) = Build();
        return CodeChecks.All(root, record);
    }

    public void Dispose()
    {
        foreach (var root in _written.Where(Directory.Exists))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Deletes the clean set's assemblies, if they were compiled. Called once, when the run ends.</summary>
    internal static void DeleteCleanAssemblies()
    {
        if (CleanAssemblies.IsValueCreated && Directory.Exists(CleanAssemblies.Value.Root))
        {
            Directory.Delete(CleanAssemblies.Value.Root, recursive: true);
        }
    }

    private static void WriteProjectFile(string root, string project)
    {
        var path = Path.Combine(root, CaseTree.Src(project));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n");
    }

    /// <summary>
    /// Writes what a restore records of a project's packages, in the part the code checks read: each assembly
    /// that stands for a package is a package whose folder is the assembly's own.
    /// </summary>
    private static void WritePackageAssets(string root, string project, IReadOnlyList<string> packages)
    {
        var library = (string path) => $"{Path.GetFileNameWithoutExtension(path)}/1.0.0";
        var assets = new
        {
            version = 3,
            targets = new Dictionary<string, object>
            {
                ["net10.0"] = packages.ToDictionary(library, path => (object)new
                {
                    type = "package",
                    compile = new Dictionary<string, object> { [Path.GetFileName(path)] = new { } },
                    runtime = new Dictionary<string, object> { [Path.GetFileName(path)] = new { } },
                }),
            },
            libraries = packages.ToDictionary(library, path => (object)new
            {
                type = "package",
                path = Path.GetFileName(Path.GetDirectoryName(path)!),
            }),
            packageFolders = packages
                .Select(path => Path.GetDirectoryName(Path.GetDirectoryName(path)!)! + Path.DirectorySeparatorChar)
                .Distinct()
                .ToDictionary(folder => folder, _ => (object)new { }),
        };

        var path = Path.Combine(root, "src", project, "obj", "project.assets.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(assets));
    }

    /// <summary>The clean set, compiled once into a temporary folder of its own.</summary>
    private sealed record CleanBuild(string Root, IReadOnlyDictionary<string, string> Paths)
    {
        public static CleanBuild Compile()
        {
            var root = Path.Combine(Path.GetTempPath(), "mybank-clean-" + Guid.NewGuid().ToString("N"));
            var paths = new Dictionary<string, string>(StringComparer.Ordinal);
            var compiled = new List<string>();
            foreach (var assembly in CleanSet.Assemblies)
            {
                var sources = assembly.Sources.Select(source => new CaseSource(Path.Combine(root, source.Path), source.Text));
                var path = CaseCompiler.Compile(
                    assembly.AssemblyName, sources, compiled, Path.Combine(root, "bin", assembly.AssemblyName));
                compiled.Add(path);
                paths.Add(assembly.Name, path);
            }

            return new CleanBuild(root, paths);
        }
    }
}

/// <summary>Deletes what the cases of the run left behind, once every test has run.</summary>
[SetUpFixture]
public sealed class CodeCaseCleanup
{
    [OneTimeTearDown]
    public void DeleteCleanAssemblies() => CodeCase.DeleteCleanAssemblies();
}
