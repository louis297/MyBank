using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MyBank.Platform.Operator;

/// <summary>What a host adds and maps to serve operator routes at its operator listener (CH2 R53 to R56 and R61).</summary>
public static class OperatorComposition
{
    /// <summary>The paths of the health checks, which every address answers (SK3 R7, CH2 R55).</summary>
    private static readonly string[] HealthPaths = ["/alive", "/health"];

    /// <summary>
    /// Adds the operator frame, with the tables of operator routes of the modules the host composes, and the operator
    /// listener: the host listens at <c>Operator:Url</c> as well as where <c>ASPNETCORE_URLS</c> says.
    /// </summary>
    public static WebApplicationBuilder AddOperatorFrame(this WebApplicationBuilder builder, params IReadOnlyList<OperatorRoute>[] tables)
    {
        IReadOnlyList<OperatorRoute> routes = [.. tables.SelectMany(table => table)];
        var credentials = new OperatorCredentials(builder.Configuration);
        builder.Services.AddSingleton(credentials);
        builder.Services.AddSingleton(provider => new OperatorFrame(routes, credentials, provider.GetRequiredService<ILogger<OperatorFrame>>()));

        if (OperatorListener.Url(builder.Configuration) is { } url)
        {
            var urls = builder.Configuration["ASPNETCORE_URLS"] is { Length: > 0 } contract ? $"{contract};{url}" : url;
            builder.WebHost.UseUrls(urls);
        }

        return builder;
    }

    /// <summary>
    /// Serves the operator listener (R55): there, an operator path goes to the operator frame, the health checks answer,
    /// and every other path answers 404 with no body. At every other address an operator path answers 404 with no body.
    /// Registered before any frame of a module, so that no other frame sees a request at the operator listener.
    /// </summary>
    public static WebApplication MapOperatorFrame(this WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(OperatorComposition).FullName!);
        var port = OperatorListener.Port(app.Configuration);
        if (port is null)
        {
            logger.LogInformation("There is no operator listener in {Variable}: no operator route is served.", "Operator__Url");
        }
        else if (app.Services.GetRequiredService<OperatorCredentials>().NoneConfigured)
        {
            logger.LogWarning("There is no operator credential in {Section}: every request to an operator route is answered unauthenticated.", OperatorCredentials.Section);
        }

        var frame = app.Services.GetRequiredService<OperatorFrame>();
        app.Use(async (context, next) =>
        {
            var isOperatorPath = OperatorPath.Is(context.Request.Path);
            if (port is not null && context.Connection.LocalPort == port)
            {
                if (isOperatorPath)
                {
                    await frame.Answer(context);
                }
                else if (HealthPaths.Any(path => context.Request.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
                {
                    await next(context);
                }
                else
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                }

                return;
            }

            if (isOperatorPath)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            await next(context);
        });
        return app;
    }
}
