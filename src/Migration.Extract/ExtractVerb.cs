using System.Globalization;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R5: the verb <c>extract &lt;folder&gt;</c>. It reads the legacy bank whole and then writes an extract of it, or writes
/// no file and says why.
/// </summary>
internal static class ExtractVerb
{
    public const string Name = "extract";

    public const string Usage = "extract <folder>";

    private const int Done = 0;
    private const int Failed = 1;
    private const int Wrong = 2;

    /// <summary>R5: the verb takes one folder.</summary>
    public static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [] => $"The verb {Name} needs a folder.",
        [_] => null,
        [_, var second, ..] => $"One argument too many: {second}.",
    };

    public static async Task<int> Run(
        IReadOnlyList<string> arguments, Func<string, string?> environment, TextWriter output, TextWriter error, TimeProvider time)
    {
        var (settings, problems) = ExtractSettings.Read(environment);
        if (settings is null)
        {
            return await Say(error, problems, Wrong);
        }

        try
        {
            var folder = Path.GetFullPath(arguments[0]);
            if (ExtractFolder.WhyNot(folder) is { } why)
            {
                return await Say(error, [why], Failed);
            }

            using var handler = FineractClient.Sockets();
            using var client = new FineractClient(settings, handler, time);
            return await Make(client, folder, output, error, time);
        }
        catch (ReadStopped stopped)
        {
            return await Say(error, [stopped.Message, "No file was written. The way on is the same command again."], Failed);
        }
        catch (Exception exception)
        {
            // Whatever else stops the verb, it says so in one line, with no stack trace.
            var what = $"{Name} failed: {exception.GetType().Name}: {exception.Message.ReplaceLineEndings(" ")}";
            return await Say(error, [what, $"A folder with no {ExtractFiles.ManifestName} is not an extract."], Failed);
        }
    }

    private static async Task<int> Make(FineractClient client, string folder, TextWriter output, TextWriter error, TimeProvider time)
    {
        var started = time.GetTimestamp();
        switch (await BankReader.Read(client))
        {
            case WhatWasFound.Refused refused:
                return await Say(error, [.. refused.Lines, "No file was written."], Failed);
            case WhatWasFound.Bank bank:
                var files = ExtractFiles.Of(bank.Read);
                await ExtractFolder.Write(folder, files.Data.Append(files.Manifest));
                return await Say(
                    output,
                    [
                        $"as-at {Member.Written(bank.Read.AsAt)}",
                        .. files.Data.Select(file => $"{file.Name} {file.Records.ToString(CultureInfo.InvariantCulture)}"),
                        $"seconds {((long)time.GetElapsedTime(started).TotalSeconds).ToString(CultureInfo.InvariantCulture)}",
                        $"extract {files.Manifest.Sha256}",
                    ],
                    Done);
            default:
                throw new InvalidOperationException();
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
