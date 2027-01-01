using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Ledger.Chart;
using MyBank.Migration.Packages;

namespace MyBank.Migration.Loading;

/// <summary>MG5 R2 and R13: the verb <c>load</c>, which has the core take a package on.</summary>
internal static class LoadVerb
{
    private const string Name = "load";

    public static Verb Verb { get; } = new(Name, $"{Name} <package>", WhatIsWrong, run => BankSide.Run(Name, NamedGlAccounts.Transit, run, (core, settings) => Carry(core, settings, run)));

    private static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [_] => null,
        [_, var second, ..] => $"One argument too many: {second}.",
        _ => $"The verb {Name} needs the folder of a package.",
    };

    private static async Task<int> Carry(IServiceProvider core, MigrationSettings settings, VerbRun run)
    {
        var package = await core.GetRequiredService<PackageReading>().Read(Path.GetFullPath(run.Arguments[0]), CancellationToken.None);
        if (await core.GetRequiredService<WhatALoadNeeds>().Lacks(package, settings.TransitAccounts, CancellationToken.None) is { Count: > 0 } lacks)
        {
            return await BankSide.Say(run.Error, lacks, ExitCode.Failed);
        }

        await BankSide.Say(run.Output, Heading.Of(package), ExitCode.Done);
        var load = new Load(
            run.Load.Around(core.GetRequiredService<ICoreOfALoad>()), core.GetRequiredService<GlAccountBalances>(), settings.TransitAccounts, run.Load.Sizes, run.Output, run.Error);
        return await load.Run(package, CancellationToken.None);
    }
}
