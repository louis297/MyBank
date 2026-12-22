using MyBank.Platform;

namespace MyBank.Payments.Store;

/// <summary>The contexts of the payments module's store, made through Platform (CH2 R6, CH4 R14).</summary>
public static class PaymentsStore
{
    /// <summary>The name of the module connection string of Payments.</summary>
    public const string ConnectionStringName = "Payments";

    public static ModuleContexts<PaymentsDbContext> Contexts(string connectionString, TimeSpan? lockTimeout = null) =>
        new(connectionString, options => new PaymentsDbContext(options), lockTimeout);
}
