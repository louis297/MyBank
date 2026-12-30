
namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R5: the verb <c>extract &lt;folder&gt;</c>. It reads the legacy bank whole and then writes an extract of it, or writes
/// no file and says why.
/// </summary>
internal static class ExtractVerb
{
    public const string Name = "extract";

    public const string Usage = "extract <folder>";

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
            using var handler = FineractClient.Sockets();
            using var client = new FineractClient(settings, handler, time);
            return await Make(client, error);
        }
        catch (ReadStopped stopped)
        {
            return await Say(error, [stopped.Message, "No file was written. The way on is the same command again."], Failed);
        }
    }

    private static async Task<int> Make(FineractClient client, TextWriter error)
    {
        switch (await BankReader.Read(client))
        {
            case WhatWasFound.Refused refused:
                return await Say(error, [.. refused.Lines, "No file was written."], Failed);
            case WhatWasFound.Bank bank:
                return await Say(error, [$"The bank was read as at {Member.Written(bank.Read.AsAt)}. The verb {Name} does not write it yet."], Failed);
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
