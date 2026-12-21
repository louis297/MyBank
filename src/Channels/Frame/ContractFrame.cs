using Microsoft.AspNetCore.Http;

namespace MyBank.Channels.Frame;

/// <summary>
/// The frame (CH1 R15): what every request to a contract path passes through. In order, it checks the credential,
/// looks for the route and calls it, and stops at the first that answers. Whatever answers, the response carries the
/// headers of R17.
/// </summary>
internal sealed class ContractFrame(Credential credential, RouteMatcher routes)
{
    public async Task Answer(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[ContractVersion.Header] = ContractVersion.Landed;
            context.Response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });

        if (!credential.IsGood(context.Request.Headers.Authorization))
        {
            context.Response.Headers.WWWAuthenticate = "Bearer";
            await Writing.Error(context, StatusCodes.Status401Unauthorized, ErrorKind.Unauthenticated);
            return;
        }

        var match = routes.Find(context.Request.Method, context.Request.Path);
        if (match.Route is null)
        {
            if (match.Allowed.Count == 0)
            {
                await Writing.Error(context, StatusCodes.Status404NotFound, ErrorKind.UnknownRoute);
                return;
            }

            context.Response.Headers.Allow = string.Join(", ", match.Allowed.Distinct());
            await Writing.Error(context, StatusCodes.Status405MethodNotAllowed, ErrorKind.UnknownRoute);
            return;
        }

        foreach (var (name, value) in match.Values!)
        {
            context.Request.RouteValues[name] = value;
        }

        var result = await match.Route.Answer(context);
        await Writing.Result(context, result);
    }
}
