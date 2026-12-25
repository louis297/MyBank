using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Store;

namespace MyBank.Core.Eod;

/// <summary>What a host adds of Core.Eod (PE3 R27), after the ledger and Core.Accounts. The host registers the clock.</summary>
public static class EodComposition
{
    /// <summary>
    /// Adds EOD (PE3 R17): bank-worker's scheduled work, with the step list, the record of a run, and what it asks of the close requests. The host
    /// has checked its setting.
    /// </summary>
    public static IServiceCollection AddEod(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(_ => EodSettings.From(configuration));
        services.AddSingleton(_ => EodStore.Contexts(configuration.GetConnectionString(LedgerStore.ConnectionStringName) ?? string.Empty));
        services.AddSingleton(provider => EodSteps.OfTheBank(provider.GetRequiredService<BooksProving>()));
        services.AddSingleton<RunRecord>();
        services.AddSingleton<EodRunning>();
        services.AddSingleton<CloseRequestsForEod>();
        services.AddSingleton<EodTick>();
        services.AddHostedService<EodWorker>();
        return services;
    }
}
