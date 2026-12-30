using System.Text;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R4 to R8: the data profile of an extract, as text. It holds what the extract holds and nothing else: no time, no
/// path, and no value of a text. The same extract gives the same bytes.
/// </summary>
internal sealed class DataProfile
{
    /// <summary>The number of the form: a change to a line, to a kind of member or to a finding changes it.</summary>
    public const int Form = 1;

    private readonly IReadOnlyList<string> _lines;

    private DataProfile(IReadOnlyList<string> lines, int found) => (_lines, Found) = (lines, found);

    /// <summary>The number of <c>found</c> lines.</summary>
    public int Found { get; }

    public static DataProfile Of(ExtractAsRead extract)
    {
        var findings = ProfileFindings.Of(extract);
        IReadOnlyList<string> lines =
        [
            $"data-profile {ProfileText.Number(Form)}",
            $"extract {extract.ManifestSha256}",
            $"as-at {Member.Written(extract.AsAt)}",
            .. DataFile.All.Select(file => $"records {file} {ProfileText.Number(extract.Records[file].Count)}"),
            .. DataFile.All.SelectMany(file => ExtractTables.Of(file).SelectMany(member => MemberLines.Of(file, member, extract.Records[file]))),
            .. findings.SelectMany(finding => finding.Lines),
        ];
        return new DataProfile(lines, findings.Sum(finding => finding.Found.Count));
    }

    /// <summary>UTF-8 with no byte order mark, and a line feed at the end of each line.</summary>
    public byte[] ToBytes() => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(string.Concat(_lines.Select(line => line + '\n')));
}
