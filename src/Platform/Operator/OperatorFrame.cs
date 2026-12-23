using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace MyBank.Platform.Operator;

/// <summary>
/// The operator frame (CH2 R53, ADR 0007 point 42): every request to an operator path at the operator listener passes
/// through it. In order it checks the operator credential, looks for the route, reads the body of a POST, and calls
/// the route, and it stops at the first that answers. Every response carries Cache-Control: no-store. A fault is
/// answered internalError, and every request is logged once, with no body.
/// </summary>
internal sealed class OperatorFrame(IReadOnlyList<OperatorRoute> routes, OperatorCredentials credentials, ILogger<OperatorFrame> logger)
{
    private const string ResultMediaType = "application/json";
    private const string ErrorMediaType = "application/problem+json";

    public async Task Answer(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });

        var traceId = (Activity.Current?.TraceId ?? ActivityTraceId.CreateRandom()).ToHexString();
        string? operatorName = null;
        try
        {
            operatorName = credentials.NameOf(context.Request.Headers.Authorization);
            if (operatorName is null)
            {
                context.Response.Headers.WWWAuthenticate = "Bearer";
                await Error(context, OperatorErrorKind.Unauthenticated, traceId);
            }
            else
            {
                await Serve(context, operatorName, traceId);
            }
        }
        catch (Exception error) when (context.RequestAborted.IsCancellationRequested || error is ConnectionResetException)
        {
            // The client gave up, which is no fault of the bank. Nobody is there to read an answer.
            logger.LogInformation(
                error,
                "Operator {Operator}: the client ended its request before it was answered: {Method} {Path}, trace id {TraceId}.",
                operatorName, context.Request.Method, context.Request.Path, traceId);
            context.Abort();
            return;
        }
        catch (Exception error)
        {
            logger.LogError(error, "A fault while answering {Method} {Path}, trace id {TraceId}.", context.Request.Method, context.Request.Path, traceId);
            if (context.Response.HasStarted)
            {
                context.Abort();
            }
            else
            {
                context.Response.Clear();
                await Error(context, OperatorErrorKind.InternalError, traceId);
            }
        }

        if (operatorName is null)
        {
            logger.LogInformation(
                "An operator request with no good credential, {Method} {Path}, answered {Status}, trace id {TraceId}.",
                context.Request.Method, context.Request.Path, context.Response.StatusCode, traceId);
        }
        else
        {
            logger.LogInformation(
                "Operator {Operator}: {Method} {Path} answered {Status}, trace id {TraceId}.",
                operatorName, context.Request.Method, context.Request.Path, context.Response.StatusCode, traceId);
        }
    }

    private async Task Serve(HttpContext context, string operatorName, string traceId)
    {
        var request = context.Request;
        var matches = routes.Select(route => (Route: route, Values: Match(route.Path, request.Path))).Where(match => match.Values is not null).ToList();
        if (matches.Count == 0)
        {
            await Error(context, OperatorErrorKind.UnknownRoute, traceId);
            return;
        }

        var (route, values) = matches.FirstOrDefault(match => string.Equals(match.Route.Method, request.Method, StringComparison.Ordinal));
        if (route is null)
        {
            context.Response.Headers.Allow = string.Join(", ", matches.Select(match => match.Route.Method).Distinct());
            await Error(context, OperatorErrorKind.MethodNotAllowed, traceId);
            return;
        }

        if (request.Query.Count > 0)
        {
            await Error(context, OperatorErrorKind.InvalidRequest, traceId, $"The query parameter '{request.Query.Keys.First()}' is not one of this route.");
            return;
        }

        IReadOnlyDictionary<string, JsonElement> fields = new Dictionary<string, JsonElement>();
        if (HttpMethods.IsPost(request.Method))
        {
            var read = await OperatorBody.Read(request, route.Fields, context.RequestAborted);
            if (read.Problem is { } problem)
            {
                await Error(context, OperatorErrorKind.InvalidRequest, traceId, problem);
                return;
            }

            fields = read.Fields!;
        }

        var answer = await route.Answer(new OperatorRequest(operatorName, fields, values!, context.RequestServices), context.RequestAborted);
        switch (answer)
        {
            case OperatorAnswer.Result result:
                context.Response.StatusCode = StatusCodes.Status200OK;
                context.Response.ContentType = ResultMediaType;
                await JsonSerializer.SerializeAsync(context.Response.Body, result.Body, result.Body.GetType(), JsonSerializerOptions.Web, context.RequestAborted);
                break;
            case OperatorAnswer.Invalid invalid:
                await Error(context, OperatorErrorKind.InvalidRequest, traceId, invalid.Detail);
                break;
            case OperatorAnswer.RequestIdReused:
                await Error(context, OperatorErrorKind.RequestIdReused, traceId);
                break;
            default:
                await Error(context, OperatorErrorKind.Unavailable, traceId);
                break;
        }
    }

    /// <summary>
    /// The values of the route's parameters when the path is the route's, or null. A path is matched whole, an empty segment counted
    /// as one (CH11 R13). Literal segments are compared without regard to letter case; a parameter is written <c>{name}</c> and matches
    /// one segment that is not empty, and its value is the segment as the server gives it, which has decoded the path once (CH11 R12).
    /// </summary>
    private static Dictionary<string, string>? Match(string routePath, PathString requestPath)
    {
        var expected = routePath.Split('/');
        var actual = (requestPath.Value ?? string.Empty).Split('/');
        if (expected.Length != actual.Length)
        {
            return null;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var at = 0; at < expected.Length; at++)
        {
            if (expected[at].StartsWith('{') && expected[at].EndsWith('}'))
            {
                if (actual[at].Length == 0)
                {
                    return null;
                }

                values[expected[at][1..^1]] = actual[at];
            }
            else if (!expected[at].Equals(actual[at], StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return values;
    }

    /// <summary>An error: the members status, kind, title, detail when there is one, and traceId, in that order.</summary>
    internal static async Task Error(HttpContext context, OperatorErrorKind kind, string traceId, string? detail = null)
    {
        context.Response.StatusCode = kind.Status;
        context.Response.ContentType = ErrorMediaType;
        await using var json = new Utf8JsonWriter(context.Response.Body);
        json.WriteStartObject();
        json.WriteNumber("status", kind.Status);
        json.WriteString("kind", kind.Name);
        json.WriteString("title", kind.Title);
        if (detail is not null)
        {
            json.WriteString("detail", detail);
        }

        json.WriteString("traceId", traceId);
        json.WriteEndObject();
        await json.FlushAsync(context.RequestAborted);
    }
}
