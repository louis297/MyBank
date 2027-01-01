using Microsoft.Extensions.DependencyInjection;
using MyBank.Migration.Domain;
using MyBank.Migration.Packages;

namespace MyBank.Migration.Reconciling;

/// <summary>MG5 R2 and R25: the verb <c>reconcile</c>, which sets a loaded core against the control totals of its package.</summary>
internal static class ReconcileVerb
{
    private const string Name = "reconcile";

    public static Verb Verb { get; } = new(Name, $"{Name} <package> <file>", WhatIsWrong, run => BankSide.Run(Name, NamedGlAccounts.Transit, run, (core, settings) => Reconcile(core, settings, run)));

    private static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [_, _] => null,
        [_, _, var third, ..] => $"One argument too many: {third}.",
        _ => $"The verb {Name} needs the folder of a package and a file.",
    };

    /// <summary>R25: where the report is to lie is looked at first, and the file is written last, once everything is worked out.</summary>
    private static async Task<int> Reconcile(IServiceProvider core, MigrationSettings settings, VerbRun run)
    {
        var (folder, file) = (Path.GetFullPath(run.Arguments[0]), Path.GetFullPath(run.Arguments[1]));
        if (ReportFile.WhyNot(file, "A reconciliation report") is { } why)
        {
            return await BankSide.Say(run.Error, [why], ExitCode.Failed);
        }

        var package = await core.GetRequiredService<PackageReading>().Read(folder, CancellationToken.None);
        switch (await core.GetRequiredService<CoreReading>().Read(package, settings.TransitAccounts, CancellationToken.None))
        {
            case CoreAnswer.Refused refused:
                return await BankSide.Say(run.Error, [refused.Why, "No reconciliation report was written."], ExitCode.Failed);
            case CoreAnswer.Found found:
                var reconciliation = Reconciliation.Of(package, found.Core, found.Own);
                await ReportFile.Write(file, reconciliation.Report());
                return await BankSide.Say(
                    run.Output,
                    [
                        .. Heading.Of(package).Take(3),
                        .. reconciliation.Layers.Select(layer => $"layer {layer.Name} {Reconciliation.Passed(layer.Passes)}"),
                        $"core {Reconciliation.Passed(reconciliation.OwnBooksAgree)}",
                        $"reconciliation {Reconciliation.Passed(reconciliation.Passes)}",
                    ],
                    reconciliation.Passes ? ExitCode.Done : ExitCode.DoesNotAgree);
            case var other:
                throw new InvalidOperationException($"No such answer: {other.GetType().Name}.");
        }
    }
}
