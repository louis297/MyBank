using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Channels.Frame;

namespace MyBank.Channels;

/// <summary>What a host adds and maps to serve the outward contract (CH1 R13).</summary>
public static class ChannelsComposition
{
    /// <summary>Adds what the frame needs, with the routes of the route table.</summary>
    public static WebApplicationBuilder AddChannels(this WebApplicationBuilder builder) => builder.AddChannels(RouteTable.Routes);

    /// <summary>Adds what the frame needs, with the given routes: for the frame's own tests.</summary>
    public static WebApplicationBuilder AddChannels(this WebApplicationBuilder builder, IReadOnlyList<ContractRoute> routes)
    {
        builder.Services.AddSingleton(new Credential(builder.Configuration));
        builder.Services.AddSingleton(new RouteMatcher(routes));
        builder.Services.AddSingleton<ContractFrame>();
        return builder;
    }

    /// <summary>Serves every contract path through the frame, and leaves every other path alone (CH1 R14).</summary>
    public static WebApplication MapChannels(this WebApplication app)
    {
        var frame = app.Services.GetRequiredService<ContractFrame>();
        app.MapWhen(context => ContractPath.Is(context.Request.Path), branch => branch.Run(frame.Answer));
        return app;
    }
}
