using MyBank.Platform;

namespace MyBank.Channels.Store;

/// <summary>The contexts of the channel store, made through Platform (CH2 R6).</summary>
public static class ChannelsStore
{
    /// <summary>The name of the module connection string of Channels.</summary>
    public const string ConnectionStringName = "Channels";

    public static ModuleContexts<ChannelsDbContext> Contexts(string connectionString, TimeSpan? lockTimeout = null) =>
        new(connectionString, options => new ChannelsDbContext(options), lockTimeout);
}
