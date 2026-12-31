using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Platform;

namespace MyBank.Core.Ledger.Store;

/// <summary>
/// The context of the ledger's store (CL1 R7, CL3 R6): the three tables of <c>0013_business_date.sql</c>, the four of
/// <c>0014_chart_and_postings.sql</c> and the two of <c>0033_batches.sql</c> in the module schema <c>core</c>, and no other. It is made through Platform, from <c>ConnectionStrings:Core</c>.
/// </summary>
public sealed class LedgerDbContext(DbContextOptions<LedgerDbContext> options) : DbContext(options)
{
    public const string Schema = "core";

    public DbSet<FirstBusinessDateRecord> FirstBusinessDates => Set<FirstBusinessDateRecord>();

    public DbSet<BusinessDateChangeRecord> BusinessDateChanges => Set<BusinessDateChangeRecord>();

    public DbSet<CloseRequestRecord> CloseRequests => Set<CloseRequestRecord>();

    public DbSet<LedgerCurrencyRecord> LedgerCurrencies => Set<LedgerCurrencyRecord>();

    public DbSet<GlAccountRecord> GlAccounts => Set<GlAccountRecord>();

    public DbSet<PostingRecord> Postings => Set<PostingRecord>();

    public DbSet<PostingLineRecord> PostingLines => Set<PostingLineRecord>();

    public DbSet<BatchBegunRecord> BatchesBegun => Set<BatchBegunRecord>();

    public DbSet<BatchEndedRecord> BatchesEnded => Set<BatchEndedRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FirstBusinessDateRecord>(FirstBusinessDate);
        modelBuilder.Entity<BusinessDateChangeRecord>(BusinessDateChange);
        modelBuilder.Entity<CloseRequestRecord>(CloseRequest);
        modelBuilder.Entity<LedgerCurrencyRecord>(LedgerCurrency);
        modelBuilder.Entity<GlAccountRecord>(GlAccount);
        modelBuilder.Entity<PostingRecord>(Posting);
        modelBuilder.Entity<PostingLineRecord>(PostingLine);
        modelBuilder.Entity<BatchBegunRecord>(BatchBegun);
        modelBuilder.Entity<BatchEndedRecord>(BatchEnded);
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

    private static void LedgerCurrency(EntityTypeBuilder<LedgerCurrencyRecord> currency)
    {
        currency.ToTable("LedgerCurrency", Schema);
        currency.HasKey(row => row.Currency);
        currency.Property(row => row.Currency).AsCurrency().ValueGeneratedNever();
        currency.Property(row => row.KeptOn).AsBusinessDate();
        Text(currency.Property(row => row.KeptBy), 35);
        currency.Property(row => row.KeptAt).AsInstant();
    }

    private static void GlAccount(EntityTypeBuilder<GlAccountRecord> account)
    {
        account.ToTable("GlAccount", Schema);
        account.HasKey(row => row.GlAccountId);
        account.Property(row => row.GlAccountId).UseIdentityColumn();
        Text(account.Property(row => row.GlAccountNumber), 20);
        account.Property(row => row.Name).HasMaxLength(140);
        Text(account.Property(row => row.GlAccountType).HasConversion(type => StoreWords.Of(type), word => StoreWords.GlAccountTypeOf(word)), 9);
        account.Property(row => row.Currency).AsCurrency();
        account.Property(row => row.OpenedOn).AsBusinessDate();
        Text(account.Property(row => row.OpenedBy), 35);
        account.Property(row => row.OpenedAt).AsInstant();
    }

    private static void Posting(EntityTypeBuilder<PostingRecord> posting)
    {
        posting.ToTable("Posting", Schema);
        posting.HasKey(row => row.PostingId);
        posting.Property(row => row.PostingId).UseIdentityColumn();
        Text(posting.Property(row => row.PostingReference), 35);
        Text(posting.Property(row => row.PostingKind).HasConversion(kind => StoreWords.Of(kind), word => StoreWords.PostingKindOf(word)), 20);
        posting.Property(row => row.BookingDate).AsBusinessDate();
        posting.Property(row => row.ValueDate).AsBusinessDate();
        posting.Property(row => row.RecordedAt).AsInstant();
        Text(posting.Property(row => row.AskedBy), 35);
        posting.Property(row => row.Narrative).HasMaxLength(280);
    }

    private static void PostingLine(EntityTypeBuilder<PostingLineRecord> line)
    {
        line.ToTable("PostingLine", Schema);
        line.HasKey(row => new { row.PostingId, row.Place });
        line.Property(row => row.PostingId).ValueGeneratedNever();
        line.Property(row => row.Place).ValueGeneratedNever();
        Text(line.Property(row => row.Side).HasConversion(side => StoreWords.Of(side), word => StoreWords.SideOf(word)), 6);
        line.Property(row => row.Currency).AsCurrency();
        line.Amount("Amount", "_amount", nameof(PostingLineRecord.Currency));
    }

    private static void BatchBegun(EntityTypeBuilder<BatchBegunRecord> batch)
    {
        batch.ToTable("BatchBegun", Schema);
        batch.HasKey(row => row.BatchNumber);
        batch.Property(row => row.BatchNumber).ValueGeneratedNever();
        Text(batch.Property(row => row.Package), 64);
        batch.Property(row => row.AsAt).AsBusinessDate();
        batch.Property(row => row.BegunOn).AsBusinessDate().ValueGeneratedOnAddOrUpdate();
        Text(batch.Property(row => row.BegunBy), 35);
        batch.Property(row => row.BegunAt).AsInstant();
    }

    private static void BatchEnded(EntityTypeBuilder<BatchEndedRecord> batch)
    {
        batch.ToTable("BatchEnded", Schema);
        batch.HasKey(row => row.BatchNumber);
        batch.Property(row => row.BatchNumber).ValueGeneratedNever();
        batch.Property(row => row.EndedOn).AsBusinessDate();
        Text(batch.Property(row => row.EndedBy), 35);
        batch.Property(row => row.EndedAt).AsInstant();
    }

    /// <summary>
    /// Text that is matched exactly is in the binary collation. Only the name of a GL account and a narrative are not: nothing
    /// matches them.
    /// </summary>
    private static void Text<T>(PropertyBuilder<T> property, int length) =>
        property.HasMaxLength(length).UseCollation(Columns.BinaryCollation);
}
