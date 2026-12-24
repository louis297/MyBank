using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Platform;

namespace MyBank.Core.Ledger.Store;

/// <summary>
/// The context of the ledger's store (CL1 R7): the three tables of <c>0013_business_date.sql</c> in the module schema <c>core</c>,
/// and no other. It is made through Platform, from <c>ConnectionStrings:Core</c>.
/// </summary>
public sealed class LedgerDbContext(DbContextOptions<LedgerDbContext> options) : DbContext(options)
{
    public const string Schema = "core";

    public DbSet<FirstBusinessDateRecord> FirstBusinessDates => Set<FirstBusinessDateRecord>();

    public DbSet<BusinessDateChangeRecord> BusinessDateChanges => Set<BusinessDateChangeRecord>();

    public DbSet<CloseRequestRecord> CloseRequests => Set<CloseRequestRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FirstBusinessDateRecord>(FirstBusinessDate);
        modelBuilder.Entity<BusinessDateChangeRecord>(BusinessDateChange);
        modelBuilder.Entity<CloseRequestRecord>(CloseRequest);
    }

    private static void FirstBusinessDate(EntityTypeBuilder<FirstBusinessDateRecord> first)
    {
        first.ToTable("FirstBusinessDate", Schema);
        first.HasKey(row => row.OneRow);
        first.Property(row => row.OneRow).ValueGeneratedNever();
        first.Property(row => row.BusinessDate).AsBusinessDate();
        Text(first.Property(row => row.CalendarMode).HasConversion(mode => StoreWords.Of(mode), word => StoreWords.CalendarModeOf(word)), 12);
        Text(first.Property(row => row.SetBy), 35);
        first.Property(row => row.SetAt).AsInstant();
    }

    private static void BusinessDateChange(EntityTypeBuilder<BusinessDateChangeRecord> change)
    {
        change.ToTable("BusinessDateChange", Schema);
        change.HasKey(row => new { row.BusinessDate, row.State });
        change.Property(row => row.BusinessDate).AsBusinessDate();
        Text(change.Property(row => row.State).HasConversion(state => StoreWords.Of(state), word => StoreWords.BusinessDateStateOf(word)).ValueGeneratedNever(), 7);
        change.Property(row => row.ChangedAt).AsInstant();
    }

    private static void CloseRequest(EntityTypeBuilder<CloseRequestRecord> request)
    {
        request.ToTable("BusinessDateCloseRequest", Schema);
        request.HasKey(row => row.BusinessDate);
        request.Property(row => row.BusinessDate).AsBusinessDate();
        Text(request.Property(row => row.RequestedBy), 35);
        request.Property(row => row.RequestedAt).AsInstant();
        Text(request.Property(row => row.State).HasConversion(state => StoreWords.Of(state), word => StoreWords.CloseRequestStateOf(word)), 9);
        Text(request.Property(row => row.RefusalReason).HasConversion(reason => StoreWords.Of(reason!.Value), word => StoreWords.CloseRefusalReasonOf(word)), 6);
        request.Property(row => row.EndedAt).AsInstant();
    }

    /// <summary>Text is matched exactly: every text column is in the binary collation.</summary>
    private static void Text<T>(PropertyBuilder<T> property, int length) =>
        property.HasMaxLength(length).UseCollation(Columns.BinaryCollation);
}
