using System.Security.Cryptography;
using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG9 R1 and R2: the verb <c>package &lt;extract&gt; &lt;control report&gt; &lt;batch number&gt; &lt;package&gt;</c>. It reads an
/// extract and a control report, and writes a package, or writes no file and says why. It reads no environment variable and no
/// clock, and asks nothing of Fineract.
/// </summary>
internal static class PackageVerb
{
    public const string Name = "package";

    public const string Usage = "package <extract> <control report> <batch number> <package>";

    private const int Done = 0;
    private const int Failed = 1;

    private const string NothingWritten = "No package was written.";

    /// <summary>R1: the verb takes the folder of an extract, a file, a batch number and a folder.</summary>
    public static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [_, _, var batchNumber, _] => BatchNumber.Read(batchNumber) is null ? $"{batchNumber} is no batch number: it is a whole number from 1 to 999999." : null,
        [_, _, _, _, var fifth, ..] => $"One argument too many: {fifth}.",
        _ => $"The verb {Name} needs the folder of an extract, a control report, a batch number and a folder.",
    };

    public static async Task<int> Run(
        IReadOnlyList<string> arguments, Func<string, string?> environment, TextWriter output, TextWriter error, TimeProvider time)
    {
        try
        {
            var (extractFolder, reportFile, folder) = (Path.GetFullPath(arguments[0]), Path.GetFullPath(arguments[1]), Path.GetFullPath(arguments[3]));
            var batchNumber = BatchNumber.Read(arguments[2])!;
            if (PackageFolder.WhyNot(folder) is { } why)
            {
                return await Say(error, [why], Failed);
            }

            var extract = await ExtractReader.Read(extractFolder);
            if (!File.Exists(reportFile))
            {
                return await Say(error, [$"{reportFile} is not there. The legacy tooling writes a control report.", NothingWritten], Failed);
            }

            // R18 and R24: the reader of the report is given its text and a date, and the transform is given nothing of it.
            var text = await File.ReadAllBytesAsync(reportFile);
            var totals = ControlTotals.Of(ControlReport.Read(text, extract.AsAt));
            switch (Transform.Of(extract))
            {
                case Transformed.Stopped stopped:
                    return await Say(
                        error,
                        [$"The transform stopped at records that no rule covers, with this number of stops: {ProfileText.Number(stopped.Stops.Count)}. {NothingWritten}", .. stopped.Stops.Select(stop => stop.Line)],
                        Failed);
                case Transformed.Brought brought:
                    var files = PackageFiles.Of(brought, batchNumber, extract, Convert.ToHexStringLower(SHA256.HashData(text)), totals);
                    await ExtractFolder.Write(folder, files.All);
                    return await Say(
                        output,
                        [
                            $"as-at {Member.Written(extract.AsAt)}",
                            $"batch {ProfileText.Number(batchNumber.Value)}",
                            .. files.Data.Select(file => $"{file.Name} {ProfileText.Number(file.Records)}"),
                            $"named {ProfileText.Number(brought.Rules.Sum(rule => rule.Named.Count))}",
                            $"package {files.Control.Sha256}",
                        ],
                        Done);
                default:
                    throw new InvalidOperationException();
            }
        }
        catch (Exception refused) when (refused is ExtractRefused or ControlReportRefused)
        {
            return await Say(error, [refused.Message, NothingWritten], Failed);
        }
        catch (Exception exception)
        {
            // Whatever else stops the verb, it says so in one line. Only the message of a file that cannot be read or written is
            // passed on: it holds a path. Any other could hold what the extract holds (R2).
            var what = exception is IOException or UnauthorizedAccessException ? $": {exception.Message.ReplaceLineEndings(" ")}" : string.Empty;
            return await Say(error, [$"{Name} failed: {exception.GetType().Name}{what}", $"A folder with no {PackageFile.Control} is not a package."], Failed);
        }
    }

    private static async Task<int> Say(TextWriter writer, IEnumerable<string> lines, int exit)
    {
        foreach (var line in lines)
        {
            await writer.WriteLineAsync(line);
        }

        return exit;
    }
}
