using System.Diagnostics;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace MyBank.Channels.Frame;

/// <summary>
/// The frame (CH1 R15): what every request to a contract path passes through. In order, it checks the credential,
/// looks for the route, reads the query (CH3 R14) and the body of a POST (CH4 R9) and calls the route, and stops at the
/// first that answers. Whatever answers, the response carries the headers of R17. A fault is answered internalError (R22).
/// </summary>
internal sealed class ContractFrame(ICredentialCheck credentials, RouteMatcher routes, ILogger<ContractFrame> logger)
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
        catch (Exception error) when (context.RequestAborted.IsCancellationRequested || error is ConnectionResetException)
        {
            // The client gave up, which is no fault of the bank. Nobody is there to read an answer.
            logger.LogInformation(
                error, "The client ended its request before it was answered: {Method} {Path}, trace id {TraceId}.", context.Request.Method, context.Request.Path, traceId);
            context.Abort();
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
            await Writing.Error(context, ErrorKind.InternalError, traceId);
        }
    }

    private async Task Serve(HttpContext context, string traceId)
    {
        if (await credentials.CallerOf(context.Request.Headers.Authorization, context.RequestAborted) is not { } caller)
        {
            context.Response.Headers.WWWAuthenticate = "Bearer";
            await Writing.Error(context, ErrorKind.Unauthenticated, traceId);
            return;
        }

        // CH7 R14: the trace says whose request it is, and which credential it presented. Neither is a secret.
        Activity.Current?.SetTag("mybank.corporate_customer.id", caller.CorporateCustomerId).SetTag("mybank.credential.id", caller.CredentialId);

        var match = routes.Find(context.Request.Method, context.Request.Path);
        if (match.Route is null)
        {
            if (match.Allowed.Count == 0)
            {
                await Writing.Error(context, ErrorKind.UnknownRoute, traceId);
                return;
            }

            context.Response.Headers.Allow = string.Join(", ", match.Allowed.Distinct());
            await Writing.Error(context, ErrorKind.UnknownRoute, traceId, status: StatusCodes.Status405MethodNotAllowed);
            return;
        }

        var query = QueryReading.Read(context.Request.QueryString, match.Route.QueryParameters);
        if (query.Parameters is null)
        {
            await Writing.Error(context, ErrorKind.InvalidRequest, traceId, query.Problem);
            return;
        }

        var body = HttpMethods.IsPost(match.Route.Method)
            ? await BodyReading.Read(context.Request, match.Route.Body, context.RequestAborted)
            : BodyReading.None;
        if (body.Strings is null)
        {
            await Writing.Error(context, ErrorKind.InvalidRequest, traceId, body.Problem, body.Status);
            return;
        }

        var request = new ContractRequest(caller.CorporateCustomerId, match.Values!, query.Parameters, body.Strings, context.RequestServices);
        switch (await match.Route.Answer(request, context.RequestAborted))
        {
            case ContractAnswer.Result result:
                await Writing.Result(context, result.Body);
                break;

            case ContractAnswer.Document document:
                await Writing.Document(context, document.MediaType, document.Body);
                break;

            case ContractAnswer.Error error:
                await Writing.Error(context, error.Kind, traceId, error.Detail);
                break;

            default:
                throw new InvalidOperationException("A route gives back a result, a document or an error.");
        }
    }

    /// <summary>
    /// The trace id of the request, as the host's telemetry has it (R24): that of the request's activity, which keeps
    /// the one of a well-formed traceparent. When the host made no activity, the frame makes one id of its own.
    /// </summary>
    private static string TraceId() =>
        (Activity.Current?.TraceId ?? ActivityTraceId.CreateRandom()).ToHexString();
}
