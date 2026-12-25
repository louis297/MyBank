using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Eod;
using MyBank.Core.Ledger.Health;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;

namespace MyBank.Core.Ledger;

/// <summary>What a host adds of the ledger (CL1 R27, CL3 R26, CL6 R17). The host registers the clock.</summary>
public static class LedgerComposition
{
    /// <summary>
    /// Adds the ledger's store and the runner of the new core's module transactions, both over the module connection string of the
    /// new core; the operations of the business date; the posting engine; the reads of the chart, of postings, of the lines of an
    /// account and of every account, of balances and of the trial balance; and the health check core:business-date, after the checks that the host added before. The host has
    /// checked its settings.
    /// </summary>
    public static IServiceCollection AddLedger(this IServiceCollection services, IConfiguration configuration)
    {
        string ConnectionString() => configuration.GetConnectionString(LedgerStore.ConnectionStringName) ?? string.Empty;
        services
            .AddSingleton(_ => LedgerStore.Contexts(ConnectionString()))
            .AddSingleton(_ => LedgerStore.Transactions(ConnectionString()))
            .AddSingleton(_ => LedgerSettings.CalendarFrom(configuration))
            .AddSingleton(provider => provider.GetRequiredService<BankCalendar>().Zone)
            .AddSingleton<FirstBusinessDateSetting>()
            .AddSingleton<BusinessDateTaking>()
            .AddSingleton<BusinessDateReading>()
            .AddSingleton<BusinessDateClosing>()
            .AddSingleton<PostingEngine>()
            .AddSingleton<PostingReading>()
            .AddSingleton<AccountLines>()
            .AddSingleton<AccountSumsReading>()
            .AddSingleton<AccountTotalsReading>()
            .AddSingleton<ChartReading>()
            .AddSingleton<GlAccountBalances>()
            .AddSingleton<TrialBalanceReading>();
        services.AddHealthChecks().Add(new HealthCheckRegistration(
            BusinessDateHealthCheck.Name,
            provider => ActivatorUtilities.CreateInstance<BusinessDateHealthCheck>(provider),
            HealthStatus.Unhealthy,
            tags: null,
            timeout: BusinessDateHealthCheck.Timeout));
        return services;
    }

    /// <summary>
    /// Adds what an operator asks of the ledger and no other work does (R19; CL3 R7, R9 and R20), beside
    /// <see cref="AddLedger"/>: what the routes of <see cref="OperatorRoutes"/> call in bank-api.
    /// </summary>
    public static IServiceCollection AddLedgerOperatorUseCases(this IServiceCollection services) => services
        .AddSingleton<CloseRequesting>()
        .AddSingleton<CurrencyKeeping>()
        .AddSingleton<GlAccountOpening>()
        .AddSingleton<GlPostings>();

    /// <summary>Adds EOD (R20), beside <see cref="AddLedger"/>: bank-worker's scheduled work. The host has checked its setting.</summary>
    public static IServiceCollection AddLedgerEod(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(_ => EodSettings.From(configuration));
        services.AddSingleton<CloseRequestsForEod>();
        services.AddSingleton<EodTick>();
        services.AddHostedService<EodWorker>();
        return services;
    }
}
