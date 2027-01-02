using MyBank.Platform;

namespace MyBank.Channels.Store;

/// <summary>The use case that gives the store figures of the <c>channels</c> module schema (CO2 R25). It changes nothing.</summary>
public sealed class StoreFiguresReading(ModuleContexts<ChannelsDbContext> contexts)
{
    public async Task<SchemaFigures> Read(CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await SchemaFigures.Of(context, cancellationToken);
    }
}
