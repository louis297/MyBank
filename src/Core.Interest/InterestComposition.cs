using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Comparisons;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Protection;
using MyBank.Core.Interest.Reads;
using MyBank.Core.Interest.States;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.TakingOn;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.WriteOffs;
using MyBank.Core.Ledger.Store;

namespace MyBank.Core.Interest;

/// <summary>
/// What a host adds of interest (PE2 R34, PE6 R28, PE4 R26, PE7 R11), after Core.Accounts and before Core.Eod: the runner of module transactions and the posting engine are the ledger's,
/// the rates are those of Core.Products, and the way by which a payment reaches an account is that of Core.Accounts. The host registers the clock.
/// </summary>
public static class InterestComposition
{
    /// <summary>
    /// Adds the store of Core.Interest, over the module connection string of the new core, and the three operations that the steps of EOD call: paying the
    /// interest of a business date, accruing it, and adjusting that of the days before it, with the tax rule. Adds the protection rule too, and the use case that takes
    /// accounts on, which a load calls and no host does (MG3 R24 and R32). The host has checked its settings.
    /// </summary>
    public static IServiceCollection AddInterest(this IServiceCollection services, IConfiguration configuration) => services
        .AddSingleton(_ => InterestStore.Contexts(configuration.GetConnectionString(LedgerStore.ConnectionStringName) ?? string.Empty))
        .AddTax()
        .AddProtection()
        .AddSingleton<TakingOnAccounts>()
        .AddSingleton<Paying>()
        .AddSingleton<Accruing>()
        .AddSingleton<Adjusting>();

    /// <summary>Adds what an operator asks of interest and no other work does, beside <see cref="AddInterest"/>: what the routes of <see cref="OperatorRoutes"/> call in bank-api.</summary>
    public static IServiceCollection AddInterestOperatorUseCases(this IServiceCollection services) => services
        .AddSingleton<PayingOffCycle>()
        .AddSingleton<WritingOff>()
        .AddSingleton<StateChanging>()
        .AddSingleton<TaxDataSetting>();

    /// <summary>Adds the reads of interest (PE2 R27 to R30, PE6 R21 to R23, MG5 R24), of tax (PE4 R14, R21 and R22) and of the single customer views (PE7 R6 and R7), beside <see cref="AddInterest"/>.</summary>
    public static IServiceCollection AddInterestReads(this IServiceCollection services) => services
        .AddSingleton<InterestReading>()
        .AddSingleton<OpeningInterestReading>()
        .AddSingleton<AccrualsReading>()
        .AddSingleton<InterestPaymentsReading>()
        .AddSingleton<InterestAdjustmentsReading>()
        .AddSingleton<AdjustedDaysReading>()
        .AddSingleton<InterestWriteOffsReading>()
        .AddSingleton<InterestComparing>()
        .AddSingleton<TaxDataReading>()
        .AddSingleton<TaxReportReading>()
        .AddSingleton<TaxReportLinesReading>()
        .AddSingleton<SingleCustomerViewReading>();
}
