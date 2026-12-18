using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MyBank.ServiceDefaults;

/// <summary>
/// What the start-up check of a host gave back, as the start sequence needs it: the exit code (0 when the host may
/// start), the problems to log, and what to log when it may start.
/// </summary>
public sealed record StartGate(int ExitCode, IReadOnlyList<string> Problems, string PassedMessage);

/// <summary>
/// The start of a host, alike for both (SK3 R11 to R13): it reads its configuration, makes its start-up check,
/// and only when that passed begins to listen. It never asks for the name of the environment.
/// </summary>
public static class BankHost
{
    private const int Failed = 1;

    /// <summary>Runs the host with the given name until it is asked to stop. Gives back the exit code.</summary>
    public static async Task<int> RunAsync(
        string[] args,
        string name,
        Func<IConfiguration, CancellationToken, Task<StartGate>> check)
    {
        var app = Build(args, name);
        await using (app)
        {
            var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(name);

            var gate = await Check(app.Configuration, name, check, logger);
            if (gate is null)
            {
                return 0;
            }

            if (gate.ExitCode != 0)
            {
                foreach (var problem in gate.Problems)
                {
                    logger.LogCritical("{Problem}", problem);
                }

                logger.LogCritical("{Host} did not start.", name);
                return gate.ExitCode;
            }

            logger.LogInformation("{Message}", gate.PassedMessage);

            try
            {
                await app.StartAsync();
            }
            catch (Exception error)
            {
                logger.LogCritical("{Host} did not start: {Reason}", name, error.Message);
                return Failed;
            }

            await app.WaitForShutdownAsync();
            return 0;
        }
    }

    /// <summary>
    /// The host from its configuration alone: its own appsettings.json, environment variables and command-line
    /// arguments (SK3 R11). Plain HTTP, where ASPNETCORE_URLS says.
    /// </summary>
    private static WebApplication Build(string[] args, string name)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Configuration
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true, reloadOnChange: false)
            .AddEnvironmentVariables()
            .AddCommandLine(args);

        builder.Logging
            .AddConfiguration(builder.Configuration.GetSection("Logging"))
            .AddSimpleConsole(console =>
            {
                console.SingleLine = true;
                console.TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff ";
            });

        builder.WebHost.UseKestrelCore();

        // The empty builder does not read ASPNETCORE_URLS on its own. The value names the port; this code does not.
        if (builder.Configuration["ASPNETCORE_URLS"] is { Length: > 0 } urls)
        {
            builder.WebHost.UseUrls(urls);
        }

        builder.AddServiceDefaults(name);

        var app = builder.Build();
        app.MapDefaultEndpoints();
        return app;
    }

    /// <summary>
    /// Makes the start-up check. A host asked to stop meanwhile (SIGTERM, or Ctrl+C) stops: null. Any failure of
    /// the check itself is a host that does not start, with exit code 1.
    /// </summary>
    private static async Task<StartGate?> Check(
        IConfiguration configuration,
        string name,
        Func<IConfiguration, CancellationToken, Task<StartGate>> check,
        ILogger logger)
    {
        using var stopping = new CancellationTokenSource();
        void Stop(PosixSignalContext context)
        {
            context.Cancel = true;
            stopping.Cancel();
        }

        using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);
        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);

        try
        {
            var gate = await check(configuration, stopping.Token);
            return stopping.IsCancellationRequested ? null : gate;
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            logger.LogInformation("{Host} was asked to stop before it started.", name);
            return null;
        }
        catch (Exception error)
        {
            return new StartGate(Failed, [$"the start-up check failed: {error.GetType().Name}: {error.Message}"], string.Empty);
        }
    }
}
