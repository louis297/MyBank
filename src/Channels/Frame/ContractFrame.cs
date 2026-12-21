using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace MyBank.Channels.Frame;

/// <summary>
/// The frame (CH1 R15): what every request to a contract path passes through. In order, it checks the credential,
/// looks for the route and calls it, and stops at the first that answers. Whatever answers, the response carries the
/// headers of R17. A fault is answered internalError (R22).
/// </summary>
internal sealed class ContractFrame(Credential credential, RouteMatcher routes, ILogger<ContractFrame> logger)
{
    public async Task Answer(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[ContractVersion.Header] = ContractVersion.Landed;
            context.Response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });

        var traceId = TraceId();
        try
        {
            await Serve(context, traceId);
        }
        catch (Exception error)
        {
            logger.LogError(error, "A fault while answering {Method} {Path}, trace id {TraceId}.", context.Request.Method, context.Request.Path, traceId);
            if (context.Response.HasStarted)
            {
                context.Abort();
                return;
            }

            context.Response.Clear();
            await Writing.Error(context, StatusCodes.Status500InternalServerError, ErrorKind.InternalError, traceId);
        }
    }

    private async Task Serve(HttpContext context, string traceId)
    {
        if (!credential.IsGood(context.Request.Headers.Authorization))
        {
            context.Response.Headers.WWWAuthenticate = "Bearer";
            await Writing.Error(context, StatusCodes.Status401Unauthorized, ErrorKind.Unauthenticated, traceId);
            return;
        }

        var match = routes.Find(context.Request.Method, context.Request.Path);
        if (match.Route is null)
        {
            if (match.Allowed.Count == 0)
            {
                await Writing.Error(context, StatusCodes.Status404NotFound, ErrorKind.UnknownRoute, traceId);
                return;
            }

            context.Response.Headers.Allow = string.Join(", ", match.Allowed.Distinct());
            await Writing.Error(context, StatusCodes.Status405MethodNotAllowed, ErrorKind.UnknownRoute, traceId);
            return;
        }

        foreach (var (name, value) in match.Values!)
        {
            context.Request.RouteValues[name] = value;
        }

        var result = await match.Route.Answer(context);
        await Writing.Result(context, result);
    }

    /// <summary>
    /// The trace id of the request, as the host's telemetry has it (R24): that of the request's activity, which keeps
    /// the one of a well-formed traceparent. When the host made no activity, the frame makes one id of its own.
    /// </summary>
    private static string TraceId() =>
        (Activity.Current?.TraceId ?? ActivityTraceId.CreateRandom()).ToHexString();
}
