using System.Globalization;
using System.Security.Cryptography;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG8 R15: the verb <c>figures &lt;extract&gt; &lt;since&gt; &lt;file&gt;</c>. It reads the second extract of a parallel run and writes the legacy figures, or writes
/// no file and says why. It reads no environment variable and no clock, and asks nothing of Fineract.
/// </summary>
internal static class FiguresVerb
{
    public const string Name = "figures";

    public const string Usage = "figures <extract> <since> <file>";

    private const int Done = 0;
    private const int Failed = 1;

    private const string NothingWritten = "No legacy figures were written.";

    /// <summary>R15: the verb takes the folder of an extract, a date and a file.</summary>
    public static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [_, var since, _] => DateOf(since) is null ? $"{since} is no date, written {Member.DateFormat}." : null,
        [_, _, _, var fourth, ..] => $"One argument too many: {fourth}.",
        _ => $"The verb {Name} needs the folder of an extract, a date and a file.",
    };

    public static async Task<int> Run(
        IReadOnlyList<string> arguments, Func<string, string?> environment, TextWriter output, TextWriter error, TimeProvider time)
    {
        try
        {
            var (folder, since, file) = (Path.GetFullPath(arguments[0]), DateOf(arguments[1])!.Value, Path.GetFullPath(arguments[2]));
            if (BalancesFile.WhyNot(file, "A file of legacy figures") is { } why)
            {
                return await Say(error, [why], Failed);
            }

            var extract = await ExtractReader.Read(folder);
            if (since >= extract.AsAt)
            {
                return await Say(error, [$"The extract is as at {Member.Written(extract.AsAt)}, which is not after {Member.Written(since)}. {NothingWritten}"], Failed);
            }

            var figures = LegacyFigures.Of(extract, since);
            var bytes = figures.ToBytes();
            await BalancesFile.Write(file, bytes);
            return await Say(
                output,
                [
                    $"since {Member.Written(since)}",
                    $"as-at {Member.Written(extract.AsAt)}",
                    $"accounts {ProfileText.Number(figures.Accounts.Count)}",
                    $"legacy-figures {Convert.ToHexStringLower(SHA256.HashData(bytes))}",
                ],
                Done);
        }
        catch (Exception refused) when (refused is ExtractRefused or FiguresStopped)
        {
            return await Say(error, [refused.Message, NothingWritten], Failed);
        }
        catch (Exception exception)
        {
            // Whatever else stops the verb, it says so in one line. Only the message of a file that cannot be read or written is
            // passed on: it holds a path. Any other could hold what the extract holds.
            var what = exception is IOException or UnauthorizedAccessException ? $": {exception.Message.ReplaceLineEndings(" ")}" : string.Empty;
            return await Say(error, [$"{Name} failed: {exception.GetType().Name}{what}"], Failed);
        }
    }

    private static DateOnly? DateOf(string text) =>
        DateOnly.TryParseExact(text, Member.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static async Task<int> Say(TextWriter writer, IEnumerable<string> lines, int exit)
    {
        foreach (var line in lines)
        {
            await writer.WriteLineAsync(line);
        }

        return exit;
    }
}
