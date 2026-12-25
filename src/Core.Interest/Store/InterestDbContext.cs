using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Platform;

namespace MyBank.Core.Interest.Store;

/// <summary>
/// The context of the store of Core.Interest (PE2 R7, PE6 R3): the three tables of <c>0024_interest.sql</c> and the three of <c>0026_interest_adjustments.sql</c>
/// in the module schema <c>core</c>, and no other: none of the accounts and none of the ledger, to which their rows point. It is made through Platform, from <c>ConnectionStrings:Core</c>.
/// </summary>
public sealed class InterestDbContext(DbContextOptions<InterestDbContext> options) : DbContext(options)
{
    public const string Schema = "core";

    public DbSet<AccrualRecord> Accruals => Set<AccrualRecord>();

    /// <summary>The interest rows: one for each account that has had an accrual (R19).</summary>
    public DbSet<AccruedInterestRecord> AccruedInterest => Set<AccruedInterestRecord>();

    public DbSet<InterestPaymentRecord> InterestPayments => Set<InterestPaymentRecord>();

    public DbSet<InterestAdjustmentRecord> InterestAdjustments => Set<InterestAdjustmentRecord>();

    /// <summary>The adjusted days: one for each interest adjustment and day (PE6 R11).</summary>
    public DbSet<InterestAdjustmentDayRecord> InterestAdjustmentDays => Set<InterestAdjustmentDayRecord>();

    public DbSet<InterestWriteOffRecord> InterestWriteOffs => Set<InterestWriteOffRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AccrualRecord>(Accrual);
        modelBuilder.Entity<AccruedInterestRecord>(Accrued);
        modelBuilder.Entity<InterestPaymentRecord>(Payment);
        modelBuilder.Entity<InterestAdjustmentRecord>(Adjustment);
        modelBuilder.Entity<InterestAdjustmentDayRecord>(AdjustedDay);
        modelBuilder.Entity<InterestWriteOffRecord>(WriteOff);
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

    private static void Adjustment(EntityTypeBuilder<InterestAdjustmentRecord> adjustment)
    {
        adjustment.ToTable("InterestAdjustment", Schema);
        adjustment.HasKey(row => new { row.AccountId, row.BusinessDate });
        adjustment.Property(row => row.AccountId).ValueGeneratedNever();
        adjustment.Property(row => row.BusinessDate).AsBusinessDate();
        adjustment.Property(row => row.Currency).AsCurrency();
        adjustment.Unrounded(nameof(InterestAdjustmentRecord.Amount), "_amount", nameof(InterestAdjustmentRecord.Currency));
        adjustment.Property(row => row.FirstValueDate).AsBusinessDate();
    }

    private static void AdjustedDay(EntityTypeBuilder<InterestAdjustmentDayRecord> day)
    {
        day.ToTable("InterestAdjustmentDay", Schema);
        day.HasKey(row => new { row.AccountId, row.BusinessDate, row.AccrualDate });
        day.Property(row => row.AccountId).ValueGeneratedNever();
        day.Property(row => row.BusinessDate).AsBusinessDate();
        day.Property(row => row.AccrualDate).AsBusinessDate();
        day.Property(row => row.Currency).AsCurrency();
        day.Amount(nameof(InterestAdjustmentDayRecord.BalanceBefore), "_balanceBefore", nameof(InterestAdjustmentDayRecord.Currency));
        day.Amount(nameof(InterestAdjustmentDayRecord.BalanceAfter), "_balanceAfter", nameof(InterestAdjustmentDayRecord.Currency));
        day.Unrounded(nameof(InterestAdjustmentDayRecord.Amount), "_amount", nameof(InterestAdjustmentDayRecord.Currency));
    }

    private static void WriteOff(EntityTypeBuilder<InterestWriteOffRecord> writeOff)
    {
        writeOff.ToTable("InterestWriteOff", Schema);
        writeOff.HasKey(row => row.InterestWriteOffId);
        writeOff.Property(row => row.InterestWriteOffId).UseIdentityColumn();
        writeOff.Property(row => row.BusinessDate).AsBusinessDate();
        writeOff.Property(row => row.Currency).AsCurrency();
        writeOff.Unrounded(nameof(InterestWriteOffRecord.AccruedInterest), "_accruedInterest", nameof(InterestWriteOffRecord.Currency));
        writeOff.Amount(nameof(InterestWriteOffRecord.Amount), "_amount", nameof(InterestWriteOffRecord.Currency));
        writeOff.Property(row => row.Reason).HasMaxLength(280);
        writeOff.Property(row => row.WrittenOffBy).HasMaxLength(35).UseCollation(Columns.BinaryCollation);
        writeOff.Property(row => row.WrittenOffAt).AsInstant();
    }
}
