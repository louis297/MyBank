namespace MyBank.Architecture.Tests;

/// <summary>
/// SK1 R8: Primitives declares no package (ADR 0001 point 11). A package whose id begins with "Aspire.", and an
/// SDK whose name does, appear only in AppHost, ServiceDefaults, BankApi and BankWorker (ADR 0001 point 43).
/// Applies to every project file under src/ and tests/.
/// </summary>
public static class PackageCheck
{
    private const string AspirePrefix = "Aspire.";

    public static IEnumerable<Failure> Run(RepositoryScan scan)
    {
        foreach (var file in scan.CSharpProjects(RepositoryScan.Src, RepositoryScan.Tests))
        {
            var shortName = file.Area == RepositoryScan.Src && file.Segments.Count == 3 ? file.Segments[1] : null;
            var declaresNoPackage = shortName is not null && ModuleTable.DeclareNoPackage.Contains(shortName);
            var mayUseAspire = shortName is not null && ModuleTable.MayUseAspire.Contains(shortName);

            foreach (var package in Packages(file))
            {
                if (declaresNoPackage)
                {
                    yield return new Failure(file.RelativePath, $"the package {package} in {shortName}", Adr0001.Point(11));
                }

                if (!mayUseAspire && IsAspire(package))
                {
                    yield return new Failure(file.RelativePath, $"the Aspire package {package}", Adr0001.Point(43));
                }
            }

            foreach (var sdk in Sdks(file).Where(sdk => !mayUseAspire && IsAspire(sdk)))
            {
                yield return new Failure(file.RelativePath, $"the Aspire SDK {sdk}", Adr0001.Point(43));
            }
        }
    }

    private static bool IsAspire(string name) => name.StartsWith(AspirePrefix, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> Packages(RepositoryFile file) =>
        file.Elements("PackageReference")
            .SelectMany(element => RepositoryPaths.SplitList((string?)element.Attribute("Include") ?? string.Empty));

    /// <summary>
    /// Every SDK a project file names: in the Sdk attribute of Project or Import (a list, each entry possibly
    /// with "/version"), and in the Name of an Sdk element.
    /// </summary>
    private static IEnumerable<string> Sdks(RepositoryFile file)
    {
        var fromAttributes = file.Elements("Project").Concat(file.Elements("Import"))
            .Select(element => (string?)element.Attribute("Sdk"))
            .OfType<string>()
            .SelectMany(RepositoryPaths.SplitList)
            .Select(entry => entry.Split('/')[0].Trim());

        var fromElements = file.Elements("Sdk")
            .Select(element => (string?)element.Attribute("Name"))
            .OfType<string>()
            .Select(name => name.Trim());

        return fromAttributes.Concat(fromElements);
    }
}
