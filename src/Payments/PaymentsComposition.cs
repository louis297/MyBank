using System.Diagnostics.Metrics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Payments.Clearing;
using MyBank.Payments.Completion;
using MyBank.Payments.Store;
using MyBank.Payments.Waiting;
using MyBank.Platform;

namespace MyBank.Payments;

/// <summary>What a host adds of the payments module (CH4 R14 and R47). The host registers the clock and the backend.</summary>
public static class PaymentsComposition
{
    /// <summary>
    /// Adds the module's store, over the module connection string of Payments; what brings an instruction to its answer, and
    /// what brings a recall to its outcome (CH6 R24), each with the booking side of the backend that the host gives it, or none
    /// (R48); what is known of a booking (R26); and the health check payments:waiting (CH7 R32), after the checks that the host
    /// added before. The booking gate is the one that the host composes, and with none it is open (CO2 R17). The host has checked its setting.
    /// </summary>
    public static IServiceCollection AddPayments(this IServiceCollection services, IConfiguration configuration, Func<IServiceProvider, IBackendBooking>? backend)
    {
        services.AddMetrics();
        services.TryAddSingleton<IBookingGate, OpenGate>();
        services.AddSingleton<GateWatch>();
        services.AddSingleton(_ => PaymentsStore.Contexts(configuration.GetConnectionString(PaymentsStore.ConnectionStringName) ?? string.Empty));
        services.AddSingleton(provider => new Answering(
            provider.GetRequiredService<ModuleContexts<PaymentsDbContext>>(),
            backend?.Invoke(provider),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<IMeterFactory>(),
            provider.GetRequiredService<ILogger<Answering>>()));
        services.AddSingleton(provider => new Recalling(
            provider.GetRequiredService<ModuleContexts<PaymentsDbContext>>(),
            backend?.Invoke(provider),
            provider.GetRequiredService<IBookingGate>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<IMeterFactory>(),
            provider.GetRequiredService<ILogger<Recalling>>()));
        services.AddSingleton<IKnownBookings, KnownBookings>();
        services.AddSingleton(_ => WaitingSettings.From(configuration));
        services.AddHealthChecks().Add(new HealthCheckRegistration(
            WaitingHealthCheck.Name,
            provider => ActivatorUtilities.CreateInstance<WaitingHealthCheck>(provider),
            HealthStatus.Unhealthy,
            tags: null,
            timeout: WaitingHealthCheck.Timeout));
        return services;
    }

    /// <summary>
    /// Adds the taking of an instruction (R17 to R22) and of a return instruction (CH6 R13 to R17), beside
    /// <see cref="AddPayments"/>: what bank-api's payment route and return route hand to.
    /// </summary>
    public static IServiceCollection AddPaymentsTaking(this IServiceCollection services) => services
        .AddSingleton<InstructionTaking>()
        .AddSingleton<IReturnTaking, ReturnTaking>();

    /// <summary>Adds completion (R24), beside <see cref="AddPayments"/>: bank-worker's scheduled work. The host has checked its setting.</summary>
    public static IServiceCollection AddPaymentsCompletion(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(_ => CompletionSettings.From(configuration));
        services.AddHostedService<CompletionWorker>();
        return services;
    }

    /// <summary>
    /// Adds what an operator asks of simulated clearing (CH5 R10 to R12 and R21), and what an operator reads of the payments
    /// module (CH10 R20 to R22), beside <see cref="AddPayments"/>: what the routes of <see cref="OperatorRoutes"/> call in bank-api. None of it asks a backend. What does, the recall of an inward
    /// payment (CH6 R30), is in <see cref="AddPayments"/>: completion uses it too.
    /// </summary>
    public static IServiceCollection AddPaymentsOperatorUseCases(this IServiceCollection services) => services
        .AddSingleton<InwardPaymentInjecting>()
        .AddSingleton<ReturnRecording>()
        .AddSingleton<WindowRequesting>()
        .AddSingleton<WindowReading>()
        .AddSingleton<WaitingWorkReading>()
        .AddSingleton<RefusedCreditReading>()
        .AddSingleton<InwardPaymentReading>()
        .AddSingleton<StoreFiguresReading>();

    /// <summary>
    /// Adds clearing (CH5 R14), beside <see cref="AddPayments"/>: bank-worker's work for simulated clearing, with the booking
    /// side of the backend that the host gives it, or none (CH5 R34). The host has checked its setting.
    /// </summary>
    public static IServiceCollection AddPaymentsClearing(this IServiceCollection services, IConfiguration configuration, Func<IServiceProvider, IBackendBooking>? backend)
    {
        services.AddSingleton(_ => ClearingSettings.From(configuration));
        services.AddSingleton(provider => new ClearingTick(
            provider.GetRequiredService<ModuleContexts<PaymentsDbContext>>(),
            backend?.Invoke(provider),
            provider.GetRequiredService<GateWatch>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<IMeterFactory>(),
            provider.GetRequiredService<ILogger<ClearingTick>>()));
        services.AddHostedService<ClearingWorker>();
        return services;
    }
}
