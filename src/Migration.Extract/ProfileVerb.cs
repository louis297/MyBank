using System.Globalization;
using System.Security.Cryptography;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R1: the verb <c>profile &lt;extract&gt; &lt;file&gt;</c>. It reads an extract and writes its data profile, or writes no
/// file and says why. It reads no environment variable and no clock, and asks nothing of Fineract.
/// </summary>
internal static class ProfileVerb
{
    public const string Name = "profile";

    public const string Usage = "profile <extract> <file>";

    private const int Done = 0;
    private const int Failed = 1;

    /// <summary>R1: the verb takes the folder of an extract and a file.</summary>
    public static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [] or [_] => $"The verb {Name} needs the folder of an extract and a file.",
        [_, _] => null,
        [_, _, var third, ..] => $"One argument too many: {third}.",
    };

    public static async Task<int> Run(
        IReadOnlyList<string> arguments, Func<string, string?> environment, TextWriter output, TextWriter error, TimeProvider time)
    {
        try
        {
            var (folder, file) = (Path.GetFullPath(arguments[0]), Path.GetFullPath(arguments[1]));
            if (ProfileFile.WhyNot(file) is { } why)
            {
                await error.WriteLineAsync(why);
                return Failed;
            }

            var extract = await ExtractReader.Read(folder);
            var profile = DataProfile.Of(extract);
            var bytes = profile.ToBytes();
            await ProfileFile.Write(file, bytes);
            await output.WriteLineAsync($"as-at {Member.Written(extract.AsAt)}");
            await output.WriteLineAsync($"records {Written(extract.Records.Values.Sum(records => records.Count))}");
            await output.WriteLineAsync($"found {Written(profile.Found)}");
            await output.WriteLineAsync($"profile {Convert.ToHexStringLower(SHA256.HashData(bytes))}");
            return Done;
        }
        catch (ExtractRefused refused)
        {
            await error.WriteLineAsync(refused.Message);
            await error.WriteLineAsync("The extract is refused. No data profile was written.");
            return Failed;
        }
        catch (Exception exception)
        {
            // Whatever else stops the verb, it says so in one line. Only the message of a file that cannot be read or written is
            // passed on: it holds a path. Any other could hold what the extract holds (R8).
            var what = exception is IOException or UnauthorizedAccessException ? $": {exception.Message.ReplaceLineEndings(" ")}" : string.Empty;
            await error.WriteLineAsync($"{Name} failed: {exception.GetType().Name}{what}");
            return Failed;
        }
    }

    private static string Written(int number) => number.ToString(CultureInfo.InvariantCulture);
}
