using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Platform;

namespace MyBank.Core.Interest.Store;

/// <summary>
/// The context of the store of Core.Interest (PE2 R7): the three tables of <c>0024_interest.sql</c> in the module schema <c>core</c>, and no other: none
/// of the accounts and none of the ledger, to which their rows point. It is made through Platform, from <c>ConnectionStrings:Core</c>.
/// </summary>
public sealed class InterestDbContext(DbContextOptions<InterestDbContext> options) : DbContext(options)
{
    public const string Schema = "core";

    public DbSet<AccrualRecord> Accruals => Set<AccrualRecord>();

    /// <summary>The interest rows: one for each account that has had an accrual (R19).</summary>
    public DbSet<AccruedInterestRecord> AccruedInterest => Set<AccruedInterestRecord>();

    public DbSet<InterestPaymentRecord> InterestPayments => Set<InterestPaymentRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AccrualRecord>(Accrual);
        modelBuilder.Entity<AccruedInterestRecord>(Accrued);
        modelBuilder.Entity<InterestPaymentRecord>(Payment);
    }

    private static void Accrual(EntityTypeBuilder<AccrualRecord> accrual)
    {
        accrual.ToTable("Accrual", Schema);
        accrual.HasKey(row => new { row.AccountId, row.BusinessDate });
        accrual.Property(row => row.AccountId).ValueGeneratedNever();
        accrual.Property(row => row.BusinessDate).AsBusinessDate();
        accrual.Property(row => row.Currency).AsCurrency();
        accrual.Unrounded(nameof(AccrualRecord.Amount), "_amount", nameof(AccrualRecord.Currency));
        accrual.Amount(nameof(AccrualRecord.Balance), "_balance", nameof(AccrualRecord.Currency));
    }

    private static void Accrued(EntityTypeBuilder<AccruedInterestRecord> accrued)
    {
        accrued.ToTable("AccruedInterest", Schema);
        accrued.HasKey(row => row.AccountId);
        accrued.Property(row => row.AccountId).ValueGeneratedNever();
        accrued.Property(row => row.Currency).AsCurrency();

        // A write names the accrued interest that it changes from (R19).
        accrued.Unrounded(nameof(AccruedInterestRecord.Amount), "_amount", nameof(AccruedInterestRecord.Currency)).IsConcurrencyToken();
        accrued.Property(row => row.AccruedThrough).AsBusinessDate();
    }

    private static void Payment(EntityTypeBuilder<InterestPaymentRecord> payment)
    {
        payment.ToTable("InterestPayment", Schema);
        payment.HasKey(row => row.InterestPaymentId);
        payment.Property(row => row.InterestPaymentId).UseIdentityColumn();
        payment.Property(row => row.BusinessDate).AsBusinessDate();
        payment.Property(row => row.Currency).AsCurrency();
        payment.Unrounded(nameof(InterestPaymentRecord.AccruedInterest), "_accruedInterest", nameof(InterestPaymentRecord.Currency));
        payment.Amount(nameof(InterestPaymentRecord.Amount), "_amount", nameof(InterestPaymentRecord.Currency));
        payment.Property(row => row.PaidBy).HasMaxLength(35).UseCollation(Columns.BinaryCollation);
        payment.Property(row => row.PaidAt).AsInstant();
    }
}
