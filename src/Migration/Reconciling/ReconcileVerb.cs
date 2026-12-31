using Microsoft.Extensions.DependencyInjection;
using MyBank.Migration.Packages;

namespace MyBank.Migration.Reconciling;

/// <summary>MG5 R2 and R25: the verb <c>reconcile</c>, which sets a loaded core against the control totals of its package.</summary>
internal static class ReconcileVerb
{
    private const string Name = "reconcile";

    public static Verb Verb { get; } = new(Name, $"{Name} <package> <file>", WhatIsWrong, run => BankSide.Run(Name, run, (core, _) => Reconcile(core, run)));

    private static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [_, _] => null,
        [_, _, var third, ..] => $"One argument too many: {third}.",
        _ => $"The verb {Name} needs the folder of a package and a file.",
    };

    private static async Task<int> Reconcile(IServiceProvider core, VerbRun run)
    {
        await core.GetRequiredService<PackageReading>().Read(Path.GetFullPath(run.Arguments[0]), CancellationToken.None);
        throw new NotImplementedException();
    }
}
