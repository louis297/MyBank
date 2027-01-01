using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Interest;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.States;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Products;
using MyBank.Migration.Comparing;
using MyBank.Migration.Forwarding;
using MyBank.Migration.Loading;
using MyBank.Migration.Packages;
using MyBank.Migration.Plans;
using MyBank.Migration.Reconciling;

namespace MyBank.Migration;

/// <summary>
/// MG5 R1 and MG8 R17: the core as the migration tool composes it: the modules that its verbs call, by the compositions that a host uses, with the same tax
/// rule and the same account number rule. Nothing is served and nothing is scheduled. A health check that a composition registers is never asked.
/// </summary>
internal static class CoreComposition
{
    public static ServiceProvider Compose(MigrationSettings settings, TextWriter error, TimeProvider time) => new ServiceCollection()
        .AddSingleton(time)
        .AddLogging(logging => logging.ClearProviders().AddProvider(new WarningsLog(error)).SetMinimumLevel(LogLevel.Warning))
        .AddLedger(settings.Configuration)
        .AddProducts(settings.Configuration)
        .AddAccounts(settings.Configuration)
        .AddInterest(settings.Configuration)
        .AddInterestReads()
        .AddSingleton<TaxDataSetting>()
        .AddSingleton<PackageReading>()
        .AddSingleton<WhatALoadNeeds>()
        .AddSingleton<ICoreOfALoad, CoreOfALoad>()
        .AddSingleton<CoreReading>()
        .AddParallelRun(settings)
        .BuildServiceProvider();

    /// <summary>What a parallel run asks of the core, and no load does. Of an operator's use cases it takes those alone that a run calls.</summary>
    private static IServiceCollection AddParallelRun(this IServiceCollection services, MigrationSettings settings) => services
        .AddMetrics()
        .AddAccountPostings()
        .AddAccountRestraints()
        .AddSingleton<PostingReversing>()
        .AddSingleton<PayingOffCycle>()
        .AddSingleton<StateChanging>()
        .AddSingleton<CloseRequesting>()
        .AddSingleton(settings)
        .AddSingleton<PlansReading>()
        .AddSingleton<WhatAForwardNeeds>()
        .AddSingleton<OwnComparisons>()
        .AddSingleton<LegacyFiguresReading>()
        .AddSingleton<CoreAfterARun>()
        .AddSingleton<ICoreOfARun, CoreOfARun>();
}

/// <summary>MG5 R21: what the core logs at the level <c>Warning</c> and above, one line each. Every other entry is dropped.</summary>
internal sealed class WarningsLog(TextWriter error) : ILoggerProvider, ILogger
{
    private readonly Lock _writing = new();

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Warning and not LogLevel.None;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
        {
            lock (_writing)
            {
                error.WriteLine($"{logLevel}: {formatter(state, exception).ReplaceLineEndings(" ")}");
            }
        }
    }

    public void Dispose()
    {
    }
}
