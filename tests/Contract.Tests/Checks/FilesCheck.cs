using System.Globalization;
using System.Text.RegularExpressions;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH1 R1 to R4: the layout of docs/contracts, the front matter of its two Markdown files, the table of versions,
/// the headings of the changelog, and that the versions agree.
/// </summary>
public static partial class FilesCheck
{
    private const string None = "none";
    private static readonly string[] TableHeader = ["Major version", "Folder", "Described", "Landed"];
    private static readonly string[] FrontMatterFields = ["title", "status", "language", "created", "updated", "related"];

    public static IEnumerable<ContractFailure> Run(ContractSet set) =>
        Layout(set)
            .Concat(set.Readme is null ? [] : FrontMatter(set.Readme))
            .Concat(set.Versions.Where(version => version.Changelog is not null).SelectMany(version => FrontMatter(version.Changelog!)))
            .Concat(set.Versions.Where(version => version.Changelog is not null).SelectMany(Headings))
            .Concat(Versions(set));

    /// <summary>R1: README.md and one folder for each major version; in a version's folder its four entries alone. Whether the landed description has to be there is for <see cref="LandedCheck"/>.</summary>
    private static IEnumerable<ContractFailure> Layout(ContractSet set)
    {
        if (set.Readme is null)
        {
            yield return new ContractFailure(ContractPaths.Readme, string.Empty, "the file is missing");
        }

        foreach (var file in set.Files.Where(file => file != ContractPaths.Readme))
        {
            yield return new ContractFailure(file, string.Empty, $"a file that does not belong in {ContractPaths.Folder}");
        }

        foreach (var folder in set.Folders)
        {
            yield return new ContractFailure(folder, string.Empty, $"a folder that is not the folder of a major version, v1 or the like");
        }

        foreach (var version in set.Versions)
        {
            var expected = new[] { ContractPaths.Description(version.Major), ContractPaths.Changelog(version.Major) };
            foreach (var missing in expected.Where(file => !version.Files.Contains(file)))
            {
                yield return new ContractFailure(missing, string.Empty, "the file is missing");
            }

            if (!version.HasExamples)
            {
                yield return new ContractFailure(ContractPaths.Examples(version.Major), string.Empty, "the folder is missing");
            }

            foreach (var file in version.Files.Except(expected).Where(file => file != ContractPaths.Landed(version.Major)))
            {
                yield return new ContractFailure(file, string.Empty, $"a file that does not belong in {version.Path}");
            }

            foreach (var folder in version.Folders.Where(folder => folder != ContractPaths.Examples(version.Major)))
            {
                yield return new ContractFailure(folder, string.Empty, $"a folder that does not belong in {version.Path}");
            }
        }
    }

    /// <summary>R1: the front matter of docs/README.md, with the status note.</summary>
    private static IEnumerable<ContractFailure> FrontMatter(MarkdownFile file)
    {
        if (file.FrontMatter is not { } fields)
        {
            yield return new ContractFailure(file.Path, "line 1", "no front matter");
            yield break;
        }

        foreach (var missing in FrontMatterFields.Where(field => !fields.ContainsKey(field)))
        {
            yield return new ContractFailure(file.Path, "front matter", $"no field {missing}");
        }

        if (fields.TryGetValue("status", out var status) && status != "note")
        {
            yield return new ContractFailure(file.Path, "front matter", $"the status is {status}, not note");
        }

        if (fields.TryGetValue("language", out var language) && language != "en")
        {
            yield return new ContractFailure(file.Path, "front matter", $"the language is {language}, not en");
        }

        foreach (var date in new[] { "created", "updated" })
        {
            if (fields.TryGetValue(date, out var value) &&
                !DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                yield return new ContractFailure(file.Path, "front matter", $"{date} is {value}, not a date yyyy-MM-dd");
            }
        }

        var heading = file.Headings(1).Select(found => found.Text).FirstOrDefault();
        if (fields.TryGetValue("title", out var title) && title != heading)
        {
            yield return new ContractFailure(file.Path, "front matter", $"the title is not the first heading, {heading ?? "which is missing"}");
        }
    }

    /// <summary>R3 and R4: each heading of the second level is a version, newest first.</summary>
    private static IEnumerable<ContractFailure> Headings(VersionFolder version)
    {
        var changelog = version.Changelog!;
        var headings = changelog.Headings(2).ToList();
        if (headings.Count == 0)
        {
            yield return new ContractFailure(changelog.Path, string.Empty, "no heading of a version");
        }

        SemanticVersion? before = null;
        foreach (var (text, line) in headings)
        {
            if (SemanticVersion.TryParse(text) is not { } parsed)
            {
                yield return new ContractFailure(changelog.Path, $"line {line}", $"the heading '{text}' is not a version");
                continue;
            }

            if (before is not null && !(parsed < before))
            {
                yield return new ContractFailure(changelog.Path, $"line {line}", $"the heading {parsed} comes after {before}: not newest first");
            }

            foreach (var failure in Major(version.Major, parsed, changelog.Path, $"line {line}"))
            {
                yield return failure;
            }

            before = parsed;
        }
    }

    /// <summary>R2 and R4: the table of versions, and that it agrees with the description and the changelog.</summary>
    private static IEnumerable<ContractFailure> Versions(ContractSet set)
    {
        if (set.Readme is not { } readme)
        {
            yield break;
        }

        var tables = readme.Tables().Where(table => table.Header.SequenceEqual(TableHeader)).ToList();
        if (tables.Count != 1)
        {
            yield return new ContractFailure(
                readme.Path,
                string.Empty,
                $"{tables.Count} tables with the columns {string.Join(", ", TableHeader)}, and not one");
            yield break;
        }

        var rows = new Dictionary<int, (int Line, SemanticVersion? Described, SemanticVersion? Landed)>();
        foreach (var (cells, line) in tables[0].Rows)
        {
            var place = $"line {line}";
            if (cells.Count != TableHeader.Length || !int.TryParse(cells[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major))
            {
                yield return new ContractFailure(readme.Path, place, "a row that does not have a major version and three more cells");
                continue;
            }

            var folder = FolderCell(cells[1]);
            if (folder != $"v{major}/")
            {
                yield return new ContractFailure(readme.Path, place, $"the folder of major version {major} is {cells[1]}, not v{major}/");
            }

            if (!rows.TryAdd(major, (line, null, null)))
            {
                yield return new ContractFailure(readme.Path, place, $"a second row for major version {major}");
                continue;
            }

            var described = SemanticVersion.TryParse(Unquote(cells[2]));
            if (described is null)
            {
                yield return new ContractFailure(readme.Path, place, $"Described is {cells[2]}, which is not a version");
            }

            SemanticVersion? landed = null;
            if (Unquote(cells[3]) != None)
            {
                landed = SemanticVersion.TryParse(Unquote(cells[3]));
                if (landed is null)
                {
                    yield return new ContractFailure(readme.Path, place, $"Landed is {cells[3]}, which is neither a version nor {None}");
                }
            }

            rows[major] = (line, described, landed);

            if (set.Versions.All(version => version.Major != major))
            {
                yield return new ContractFailure(readme.Path, place, $"the row of {folder ?? cells[1]} names no folder that is there: no folder {ContractPaths.VersionFolder(major)}");
            }
        }

        foreach (var version in set.Versions)
        {
            if (!rows.TryGetValue(version.Major, out var row))
            {
                yield return new ContractFailure(version.Path, string.Empty, $"a folder that has no row in the table of {readme.Path}");
                continue;
            }

            foreach (var failure in Agree(readme.Path, $"line {row.Line}", version, row.Described, row.Landed))
            {
                yield return failure;
            }
        }
    }

    private static IEnumerable<ContractFailure> Agree(string readme, string place, VersionFolder version, SemanticVersion? described, SemanticVersion? landed)
    {
        if (described is not null)
        {
            foreach (var failure in Major(version.Major, described, readme, place))
            {
                yield return failure;
            }

            if (version.Description?.Version is { } written && written != described.ToString())
            {
                yield return new ContractFailure(
                    readme,
                    place,
                    $"Described is {described}, and the info.version of {version.Description.Path} is {written}");
            }
        }

        if (version.Description?.Version is { } descriptionVersion)
        {
            if (SemanticVersion.TryParse(descriptionVersion) is { } parsed)
            {
                foreach (var failure in Major(version.Major, parsed, version.Description.Path, "info.version"))
                {
                    yield return failure;
                }
            }
            else
            {
                yield return new ContractFailure(version.Description.Path, "info.version", $"{descriptionVersion} is not a version");
            }
        }

        var headings = version.Changelog?.Headings(2).ToList() ?? [];
        if (described is not null && version.Changelog is not null && headings.Count > 0 && headings[0].Text != described.ToString())
        {
            yield return new ContractFailure(
                version.Changelog.Path,
                $"line {headings[0].Line}",
                $"the first heading is {headings[0].Text}, and the described version is {described}");
        }

        if (landed is not null)
        {
            foreach (var failure in Major(version.Major, landed, readme, place))
            {
                yield return failure;
            }

            if (described is not null && landed > described)
            {
                yield return new ContractFailure(readme, place, $"Landed is {landed}, above the described version {described}");
            }

            if (version.Changelog is not null && headings.All(heading => heading.Text != landed.ToString()))
            {
                yield return new ContractFailure(readme, place, $"Landed is {landed}, which is no heading of {version.Changelog.Path}");
            }
        }
    }

    /// <summary>R4: in the folder of major version 1 a version's major number is 0 or 1; in another, it is the folder's.</summary>
    private static IEnumerable<ContractFailure> Major(int folder, SemanticVersion version, string file, string place)
    {
        var allowed = folder == 1 ? version.Major is 0 or 1 : version.Major == folder;
        if (!allowed)
        {
            yield return new ContractFailure(file, place, $"the version {version} has the major number {version.Major}, which v{folder}/ cannot hold");
        }
    }

    private static string Unquote(string cell) => cell.Trim().Trim('`');

    /// <summary>The folder a cell names: the text of a link, [v1/](v1/), or the cell itself.</summary>
    private static string? FolderCell(string cell) =>
        LinkText().Match(cell) is { Success: true } link ? link.Groups[1].Value : Unquote(cell);

    [GeneratedRegex(@"^\[([^\]]*)\]\(([^)]*)\)$")]
    private static partial Regex LinkText();
}
