using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Platform;

namespace MyBank.Core.Interest.Store;

/// <summary>
/// The context of the store of Core.Interest (PE2 R7, PE6 R3, PE4 R3, MG3 R3): the three tables of <c>0024_interest.sql</c>, the three of
/// <c>0026_interest_adjustments.sql</c>, the two of <c>0028_tax.sql</c> and the one of <c>0032_opening_accrued_interest.sql</c> in the module schema <c>core</c>, and no other: none of the accounts and none of the ledger, to which their rows point. It is made through Platform, from <c>ConnectionStrings:Core</c>.
/// </summary>
public sealed class InterestDbContext(DbContextOptions<InterestDbContext> options) : DbContext(options)
{
    public const string Schema = "core";

    public DbSet<AccrualRecord> Accruals => Set<AccrualRecord>();

    /// <summary>The interest rows: one for each account that has had an accrual, or was taken on with an opening accrued interest (R19; MG3 R22).</summary>
    public DbSet<AccruedInterestRecord> AccruedInterest => Set<AccruedInterestRecord>();

    /// <summary>The opening accrued interest: one for each account that was taken on under a product that pays interest (MG3 R21).</summary>
    public DbSet<OpeningAccruedInterestRecord> OpeningAccruedInterest => Set<OpeningAccruedInterestRecord>();

    public DbSet<InterestPaymentRecord> InterestPayments => Set<InterestPaymentRecord>();

    public DbSet<InterestAdjustmentRecord> InterestAdjustments => Set<InterestAdjustmentRecord>();

    /// <summary>The adjusted days: one for each interest adjustment and day (PE6 R11).</summary>
    public DbSet<InterestAdjustmentDayRecord> InterestAdjustmentDays => Set<InterestAdjustmentDayRecord>();

    public DbSet<InterestWriteOffRecord> InterestWriteOffs => Set<InterestWriteOffRecord>();

    /// <summary>The tax data records of every customer (PE4 R12).</summary>
    public DbSet<CustomerTaxDataRecord> CustomerTaxData => Set<CustomerTaxDataRecord>();

    /// <summary>The withholdings: one for each interest payment that tax was looked at for (PE4 R15).</summary>
    public DbSet<WithholdingRecord> Withholdings => Set<WithholdingRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AccrualRecord>(Accrual);
        modelBuilder.Entity<AccruedInterestRecord>(Accrued);
        modelBuilder.Entity<OpeningAccruedInterestRecord>(Opening);
        modelBuilder.Entity<InterestPaymentRecord>(Payment);
        modelBuilder.Entity<InterestAdjustmentRecord>(Adjustment);
        modelBuilder.Entity<InterestAdjustmentDayRecord>(AdjustedDay);
        modelBuilder.Entity<InterestWriteOffRecord>(WriteOff);
        modelBuilder.Entity<CustomerTaxDataRecord>(TaxData);
        modelBuilder.Entity<WithholdingRecord>(Withholding);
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

    private static void Opening(EntityTypeBuilder<OpeningAccruedInterestRecord> opening)
    {
        opening.ToTable("OpeningAccruedInterest", Schema);
        opening.HasKey(row => row.AccountId);
        opening.Property(row => row.AccountId).ValueGeneratedNever();
        opening.Property(row => row.Currency).AsCurrency();
        opening.Unrounded(nameof(OpeningAccruedInterestRecord.Amount), "_amount", nameof(OpeningAccruedInterestRecord.Currency));
        opening.Property(row => row.AsAt).AsBusinessDate();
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

    private static void TaxData(EntityTypeBuilder<CustomerTaxDataRecord> taxData)
    {
        taxData.ToTable("CustomerTaxData", Schema);
        taxData.HasKey(row => new { row.CustomerNumber, row.TaxDataNumber });
        Text(taxData.Property(row => row.CustomerNumber).ValueGeneratedNever(), 7);
        taxData.Property(row => row.TaxDataNumber).ValueGeneratedNever();
        taxData.Property(row => row.HoldsFrom).AsBusinessDate();
        Text(taxData.Property(row => row.TaxNumber), 20);
        Rate(taxData.Property(row => row.ChosenRate));
        taxData.Property(row => row.SetOn).AsBusinessDate();
        Text(taxData.Property(row => row.SetBy), 35);
        taxData.Property(row => row.SetAt).AsInstant();
        Text(taxData.Property(row => row.RequestId), 35);
    }

    private static void Withholding(EntityTypeBuilder<WithholdingRecord> withholding)
    {
        withholding.ToTable("Withholding", Schema);
        withholding.HasKey(row => row.InterestPaymentId);
        withholding.Property(row => row.InterestPaymentId).ValueGeneratedNever();
        withholding.Property(row => row.Currency).AsCurrency();
        Text(withholding.Property(row => row.CustomerNumber), 7);
        Text(withholding.Property(row => row.Treatment).HasConversion(treatment => treatment.Word(), word => TreatmentOf(word)), 12);
        Rate(withholding.Property(row => row.Rate));
        withholding.Amount(nameof(WithholdingRecord.Amount), "_amount", nameof(WithholdingRecord.Currency));
    }

    /// <summary>A tax rate, as its percentage. The types keep a rate with more than two decimal places from reaching the driver (PE4 R3).</summary>
    private static void Rate(PropertyBuilder<decimal?> rate) => rate.HasColumnType("decimal(5,2)").HasPrecision(5, 2);

    private static void Text<T>(PropertyBuilder<T> text, int length) => text.HasMaxLength(length).UseCollation(Columns.BinaryCollation);

    /// <summary>The treatment of the word that a row holds. The database keeps the words.</summary>
    private static Treatment TreatmentOf(string word) =>
        Treatments.TryOf(word, out var treatment) ? treatment.Value : throw new InvalidOperationException($"'{word}' is no treatment of the tables of tax.");
}
