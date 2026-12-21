using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MyBank.Platform.Operator;

/// <summary>What a host adds and maps to serve operator routes through the operator frame (CH2 R53 and R61).</summary>
public static class OperatorComposition
{
    /// <summary>Adds the operator frame, with the tables of operator routes of the modules the host composes.</summary>
    public static WebApplicationBuilder AddOperatorFrame(this WebApplicationBuilder builder, params IReadOnlyList<OperatorRoute>[] tables)
    {
        IReadOnlyList<OperatorRoute> routes = [.. tables.SelectMany(table => table)];
        var credentials = new OperatorCredentials(builder.Configuration);
        builder.Services.AddSingleton(provider => new OperatorFrame(routes, credentials, provider.GetRequiredService<ILogger<OperatorFrame>>()));
        return builder;
    }

    /// <summary>Serves every operator path through the operator frame.</summary>
    public static WebApplication MapOperatorFrame(this WebApplication app)
    {
        var frame = app.Services.GetRequiredService<OperatorFrame>();
        app.MapWhen(context => OperatorPath.Is(context.Request.Path), branch => branch.Run(frame.Answer));
        return app;
    }
}
