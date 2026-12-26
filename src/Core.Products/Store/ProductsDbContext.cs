using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Platform;

namespace MyBank.Core.Products.Store;

/// <summary>
/// The context of the store of Core.Products (PE1 R5, PE2 R7, PE5 R3): the three tables of <c>0020_products.sql</c> in the module schema <c>core</c>, and no
/// other: none of the ledger, and none of the accounts. It is made through Platform, from <c>ConnectionStrings:Core</c>.
/// </summary>
public sealed class ProductsDbContext(DbContextOptions<ProductsDbContext> options) : DbContext(options)
{
    public const string Schema = "core";

    private const int ProductCode = 20;

    public DbSet<ProductRecord> Products => Set<ProductRecord>();

    public DbSet<RateSetRecord> RateSets => Set<RateSetRecord>();

    public DbSet<RateTierRecord> RateTiers => Set<RateTierRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProductRecord>(Product);
        modelBuilder.Entity<RateSetRecord>(RateSet);
        modelBuilder.Entity<RateTierRecord>(RateTier);
    }

    private static void Product(EntityTypeBuilder<ProductRecord> product)
    {
        product.ToTable("Product", Schema);
        product.HasKey(row => row.ProductCode);
        Text(product.Property(row => row.ProductCode).ValueGeneratedNever(), ProductCode);
        product.Property(row => row.Name).HasMaxLength(140);
        product.Property(row => row.Currency).AsCurrency();
        Text(product.Property(row => row.GlAccountNumber), 20);
        Text(product.Property(row => row.DayCount), 20);
        Text(product.Property(row => row.InterestExpenseGlAccountNumber), 20);
        Text(product.Property(row => row.InterestPayableGlAccountNumber), 20);
        Text(product.Property(row => row.TaxPayableGlAccountNumber), 20);
        product.Property(row => row.OpenedOn).AsBusinessDate();
        Text(product.Property(row => row.OpenedBy), 35);
        product.Property(row => row.OpenedAt).AsInstant();
    }

    private static void RateSet(EntityTypeBuilder<RateSetRecord> rateSet)
    {
        rateSet.ToTable("RateSet", Schema);
        rateSet.HasKey(row => new { row.ProductCode, row.RateSetNumber });
        rateSet.HasOne<ProductRecord>().WithMany().HasForeignKey(row => row.ProductCode).OnDelete(DeleteBehavior.NoAction);
        Text(rateSet.Property(row => row.ProductCode), ProductCode);
        rateSet.Property(row => row.RateSetNumber).ValueGeneratedNever();
        rateSet.Property(row => row.Currency).AsCurrency();
        rateSet.Property(row => row.HoldsFrom).AsBusinessDate();
        rateSet.Property(row => row.SetOn).AsBusinessDate();
        Text(rateSet.Property(row => row.SetBy), 35);
        rateSet.Property(row => row.SetAt).AsInstant();
        Text(rateSet.Property(row => row.RequestId), 35);
    }

    private static void RateTier(EntityTypeBuilder<RateTierRecord> tier)
    {
        tier.ToTable("RateTier", Schema);
        tier.HasKey(row => new { row.ProductCode, row.RateSetNumber, row.Place });
        tier.HasOne<RateSetRecord>().WithMany().HasForeignKey(row => new { row.ProductCode, row.RateSetNumber }).OnDelete(DeleteBehavior.NoAction);
        Text(tier.Property(row => row.ProductCode), ProductCode);
        tier.Property(row => row.Place).ValueGeneratedNever();
        tier.Property(row => row.Currency).AsCurrency();
        tier.Amount(nameof(RateTierRecord.FromAmount), "_fromAmount", nameof(RateTierRecord.Currency));
        tier.Property(row => row.AnnualRate).HasColumnType("decimal(7,4)").HasPrecision(7, 4);
    }

    /// <summary>Text that is matched exactly is in the binary collation. The name of a product is not: nothing matches it.</summary>
    private static void Text<T>(PropertyBuilder<T> property, int length) =>
        property.HasMaxLength(length).UseCollation(Columns.BinaryCollation);
}
