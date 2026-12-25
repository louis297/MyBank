using Microsoft.EntityFrameworkCore;
using MyBank.Core.Products.Domain;

namespace MyBank.Core.Products.Store;

/// <summary>The row of a product, for the transaction that gives the product a rate set (PE1 R19).</summary>
internal static class LockedProduct
{
    /// <summary>
    /// Takes an update lock on the row, which is held to the end of the transaction: the changes of one product are made one after the other,
    /// and none of another product waits. The business date lock is taken before it.
    /// </summary>
    public static async Task Lock(this ProductsDbContext context, ProductCode code, CancellationToken cancellationToken)
    {
        var rows = await context.Products
            .FromSql($"SELECT * FROM core.Product WITH (UPDLOCK, ROWLOCK, FORCESEEK) WHERE ProductCode = {code.Value}")
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        _ = rows.Single();
    }
}
