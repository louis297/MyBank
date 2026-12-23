using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Channels.Backend;
using MyBank.Channels.Credentials;
using MyBank.Channels.Customers;
using MyBank.Channels.Feeds;
using MyBank.Channels.Frame;
using MyBank.Channels.Health;
using MyBank.Channels.Intake;
using MyBank.Channels.Store;
using MyBank.Payments;
using MyBank.Platform;

namespace MyBank.Channels;

/// <summary>What a host adds and maps to serve the outward contract (CH1 R13).</summary>
public static class ChannelsComposition
{
    /// <summary>Adds what the frame needs, with the routes of the route table, and with the stand-in credentials.</summary>
    public static WebApplicationBuilder AddChannels(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<ICredentialCheck>(new Credential(builder.Configuration));
        return builder.AddChannels(RouteTable.Routes);
    }

    /// <summary>
    /// Adds what the frame needs, with the given routes: for the frame's own tests, which also say what checks a credential
    /// (CH7 R36).
    /// </summary>
    public static WebApplicationBuilder AddChannels(this WebApplicationBuilder builder, IReadOnlyList<ContractRoute> routes)
    {
        builder.Services.AddSingleton(new RouteMatcher(routes));
        builder.Services.AddSingleton<ContractFrame>();
        return builder;
    }

    /// <summary>
    /// Adds the channel store (CH2 R48): its contexts, over the module connection string of Channels, and the health
    /// check <c>channels:feeds</c> (R47).
    /// </summary>
    public static IServiceCollection AddChannelsStore(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(_ => ChannelsStore.Contexts(configuration.GetConnectionString(ChannelsStore.ConnectionStringName) ?? string.Empty));
        services.AddSingleton<FeedStarting>();
        services.AddSingleton<CorporateCustomerMaking>();
        services.AddSingleton<AccountGiving>();
        services.AddSingleton<AccountReading>();
        services.AddSingleton<FeedReading>();
        services.AddHealthChecks().Add(new HealthCheckRegistration(
            FeedsHealthCheck.Name,
            provider => ActivatorUtilities.CreateInstance<FeedsHealthCheck>(provider),
            HealthStatus.Unhealthy,
            tags: null,
            timeout: FeedsHealthCheck.Limit));
        return services;
    }

    /// <summary>
    /// Adds the issuing, the withdrawing and the reading of credentials (CH7 R34), beside <see cref="AddChannelsStore"/>: what
    /// the routes of <see cref="OperatorRoutes"/> call in bank-api.
    /// </summary>
    public static IServiceCollection AddChannelsCredentials(this IServiceCollection services) => services
        .AddSingleton<ICredentialCheck, CredentialCheck>()
        .AddSingleton<CredentialIssuing>()
        .AddSingleton<CredentialWithdrawing>()
        .AddSingleton<CredentialReading>();

    /// <summary>
    /// Adds intake (CH2 R32 and R49) with the backend the host gives it, or none: bank-worker's scheduled work. The
    /// host has checked the settings (R50), registers the clock and the backend, and adds the payments module, which
    /// intake asks what it knows of a booking (CH4 R43).
    /// </summary>
    public static IServiceCollection AddChannelsIntake(this IServiceCollection services, IConfiguration configuration, Func<IServiceProvider, IBackendActivity>? backend)
    {
        services.AddMetrics();
        services.AddSingleton<FeedAlerts>();
        services.AddSingleton(_ => IntakeSettings.From(configuration));
        services.AddHostedService(provider => new IntakeWorker(
            provider.GetRequiredService<ModuleContexts<ChannelsDbContext>>(),
            backend?.Invoke(provider),
            provider.GetRequiredService<IKnownBookings>(),
            provider.GetRequiredService<IntakeSettings>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<FeedAlerts>(),
            provider.GetRequiredService<IHostApplicationLifetime>(),
            provider.GetRequiredService<ILoggerFactory>()));
        return services;
    }

    /// <summary>
    /// Adds the backend watch and the health check <c>channels:backend</c> (CH9 R27 and R28), with the backend the host
    /// gives it, or nothing when it has none. The host has checked the setting, and registers the clock and the backend.
    /// </summary>
    public static IServiceCollection AddChannelsBackendWatch(this IServiceCollection services, IConfiguration configuration, Func<IServiceProvider, IBackendBusinessDate>? backend)
    {
        if (backend is null)
        {
            return services;
        }

        services.AddMetrics();
        services.AddSingleton(_ => BackendWatchSettings.From(configuration));
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<BackendWatch>(provider, backend(provider)));
        services.AddHostedService(provider => provider.GetRequiredService<BackendWatch>());
        services.AddHealthChecks().AddCheck<BackendHealthCheck>(BackendHealthCheck.Name);
        return services;
    }

    /// <summary>
    /// Serves every contract path through the frame, and leaves every other path alone (CH1 R14). With no stand-in
    /// credential at all, it says so once, at level Warning (R20).
    /// </summary>
    public static WebApplication MapChannels(this WebApplication app)
    {
        if (app.Services.GetRequiredService<ICredentialCheck>() is Credential { NoneConfigured: true })
        {
            app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ChannelsComposition).FullName!).LogWarning(
                "There is no stand-in credential in {Section}: every request to a contract path is answered unauthenticated.",
                StandInCredentials.Section);
        }

        var frame = app.Services.GetRequiredService<ContractFrame>();
        app.MapWhen(context => ContractPath.Is(context.Request.Path), branch => branch.Run(frame.Answer));
        return app;
    }
}
