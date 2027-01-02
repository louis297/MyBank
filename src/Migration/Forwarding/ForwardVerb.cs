using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Migration.Domain;
using MyBank.Migration.Packages;
using MyBank.Migration.Plans;

namespace MyBank.Migration.Forwarding;

/// <summary>MG8 R16: the verb <c>forward</c>, which gives the new core the business of a parallel run.</summary>
internal static class ForwardVerb
{
    private const string Name = "forward";

    public static Verb Verb { get; } =
        new(Name, $"{Name} <package> <plans>", WhatIsWrong, run => BankSide.Run(Name, NamedGlAccounts.Settlement, run, (core, settings) => Carry(core, settings, run)));

    private static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [_, _] => null,
        [_, _, var third, ..] => $"One argument too many: {third}.",
        _ => $"The verb {Name} needs the folder of a package and the folder of the plans.",
    };

    private static async Task<int> Carry(IServiceProvider core, MigrationSettings settings, VerbRun run)
    {
        var package = await core.GetRequiredService<PackageReading>().Read(Path.GetFullPath(run.Arguments[0]), CancellationToken.None);
        var plans = await core.GetRequiredService<PlansReading>().Read(Path.GetFullPath(run.Arguments[1]), package.AsAt, CancellationToken.None);
        if (await core.GetRequiredService<WhatAForwardNeeds>().Lacks(package, plans.Dates, settings.SettlementAccounts, CancellationToken.None) is { Count: > 0 } lacks)
        {
            return await BankSide.Say(run.Error, lacks, ExitCode.Failed);
        }

        var dates = core.GetRequiredService<BusinessDateReading>();
        var current = (await dates.Picture(CancellationToken.None)).Current!;
        await BankSide.Say(run.Output, [$"package {package.Name}", $"dates {plans.Dates.First} {plans.Dates.Last}", $"business-date {current.Date}"], ExitCode.Done);
        var business = BusinessOfARun.Of(package.Accounts.Select(account => account.Account.Number), plans);
        var forward = new Forward(
            run.Forward.Around(core.GetRequiredService<ICoreOfARun>()),
            dates,
            core.GetRequiredService<OwnComparisons>(),
            business,
            run.Forward.Pause ?? ((time, token) => Task.Delay(time, run.Time, token)),
            run.Time,
            run.Output);
        return await forward.Run(current, CancellationToken.None) ? ExitCode.Done : ExitCode.DoesNotAgree;
    }
}
