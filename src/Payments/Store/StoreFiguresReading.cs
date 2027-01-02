using MyBank.Platform;

namespace MyBank.Payments.Store;

/// <summary>The use case that gives the store figures of the <c>payments</c> module schema (CO2 R25). It changes nothing.</summary>
public sealed class StoreFiguresReading(ModuleContexts<PaymentsDbContext> contexts)
{
    public async Task<SchemaFigures> Read(CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await SchemaFigures.Of(context, cancellationToken);
    }
}
