using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Eod.Health;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Store;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Store;

namespace MyBank.Core.Eod;

/// <summary>What a host adds of Core.Eod (PE3 R27), after the ledger, Core.Accounts and Core.Interest. The host registers the clock.</summary>
public static class EodComposition
{
    /// <summary>
    /// Adds what every host has of EOD: the store of Core.Eod over the module connection string of the new core, the step list, whose steps call Core.Interest,
    /// the operation that makes accounts dormant and, as the last, the use case that proves the books, and the read of a run. The host has checked its settings.
    /// </summary>
    public static IServiceCollection AddEod(this IServiceCollection services, IConfiguration configuration) => services
        .AddSingleton(_ => EodStore.Contexts(configuration.GetConnectionString(LedgerStore.ConnectionStringName) ?? string.Empty))
        .AddSingleton(provider => EodSteps.OfTheBank(
            provider.GetRequiredService<Paying>(), provider.GetRequiredService<Accruing>(), provider.GetRequiredService<Adjusting>(), provider.GetRequiredService<MakingDormant>(),
            provider.GetRequiredService<BooksProving>()))
        .AddSingleton<RunReading>();

    /// <summary>Adds the health check core:eod (R25), beside <see cref="AddEod"/> and after the checks that the host added before.</summary>
    public static IServiceCollection AddEodHealthCheck(this IServiceCollection services)
    {
        services.AddHealthChecks().Add(new HealthCheckRegistration(
            EodHealthCheck.Name,
            provider => ActivatorUtilities.CreateInstance<EodHealthCheck>(provider),
            HealthStatus.Unhealthy,
            tags: null,
            timeout: EodHealthCheck.Timeout));
        return services;
    }

    /// <summary>
    /// Adds the scheduled work of EOD (R17), beside <see cref="AddEod"/>: the tick of bank-worker, the runs that it makes with their record, and what
    /// it asks of the close requests. No other host has it.
    /// </summary>
    public static IServiceCollection AddEodWork(this IServiceCollection services, IConfiguration configuration) => services
        .AddSingleton(_ => EodSettings.From(configuration))
        .AddSingleton<RunRecord>()
        .AddSingleton<EodRunning>()
        .AddSingleton<CloseRequestsForEod>()
        .AddSingleton<EodTick>()
        .AddHostedService<EodWorker>();
}
