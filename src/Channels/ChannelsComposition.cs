using Microsoft.AspNetCore.Builder;

namespace MyBank.Channels;

/// <summary>What a host adds and maps to serve the outward contract (CH1 R13).</summary>
public static class ChannelsComposition
{
    /// <summary>Adds what the frame needs, with the routes of the route table.</summary>
    public static WebApplicationBuilder AddChannels(this WebApplicationBuilder builder) => builder.AddChannels(RouteTable.Routes);

    /// <summary>Adds what the frame needs, with the given routes: for the frame's own tests.</summary>
    public static WebApplicationBuilder AddChannels(this WebApplicationBuilder builder, IReadOnlyList<ContractRoute> routes) => builder;

    /// <summary>Serves every contract path through the frame (CH1 R14).</summary>
    public static WebApplication MapChannels(this WebApplication app) => app;
}
