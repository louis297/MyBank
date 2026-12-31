using Microsoft.Extensions.DependencyInjection;
using MyBank.Migration.Packages;

namespace MyBank.Migration.Loading;

/// <summary>MG5 R2 and R13: the verb <c>load</c>, which has the core take a package on.</summary>
internal static class LoadVerb
{
    private const string Name = "load";

    public static Verb Verb { get; } = new(Name, $"{Name} <package>", WhatIsWrong, run => BankSide.Run(Name, run, (core, settings) => Load(core, settings, run)));

    private static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [_] => null,
        [_, var second, ..] => $"One argument too many: {second}.",
        _ => $"The verb {Name} needs the folder of a package.",
    };

    private static async Task<int> Load(IServiceProvider core, MigrationSettings settings, VerbRun run)
    {
        var package = await core.GetRequiredService<PackageReading>().Read(Path.GetFullPath(run.Arguments[0]), CancellationToken.None);
        if (await core.GetRequiredService<WhatALoadNeeds>().Lacks(package, settings.TransitAccounts, CancellationToken.None) is { Count: > 0 } lacks)
        {
            return await BankSide.Say(run.Error, lacks, ExitCode.Failed);
        }

        return await BankSide.Say(run.Output, Heading.Of(package), ExitCode.Done);
    }
}
