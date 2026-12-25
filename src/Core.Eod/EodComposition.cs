using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Ledger.BusinessDates;

namespace MyBank.Core.Eod;

/// <summary>What a host adds of Core.Eod (PE3 R27), after the ledger and Core.Accounts. The host registers the clock.</summary>
public static class EodComposition
{
    /// <summary>
    /// Adds EOD (PE3 R17): bank-worker's scheduled work, with what it asks of the close requests. The host has checked its setting.
    /// </summary>
    public static IServiceCollection AddEod(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(_ => EodSettings.From(configuration));
        services.AddSingleton<CloseRequestsForEod>();
        services.AddSingleton<EodTick>();
        services.AddHostedService<EodWorker>();
        return services;
    }
}
