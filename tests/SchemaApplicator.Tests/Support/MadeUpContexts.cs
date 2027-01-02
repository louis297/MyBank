using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.SchemaApplicator.Tests.Support;

/// <summary>A row of channels.Feed, in plain types, for the made-up contexts of the model test (CH2 R13).</summary>
public sealed class MadeUpFeed
{
    public decimal MarkedAmount;

    public int FeedId { get; set; }

    public string AccountNumber { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public Currency? MarkedCurrency { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public string StartedBy { get; set; } = string.Empty;

    public string? IntakePosition { get; set; }

    public long LastSequenceNumber { get; set; }

    public decimal LastStatementBalance { get; set; }

    public long ServingLimit { get; set; }

    public DateTimeOffset? StoppedSince { get; set; }

    public string? StopReason { get; set; }

    public string? StopItemBackend { get; set; }

    public string? StopItemId { get; set; }

    public DateTimeOffset? LastAgreedCheckAt { get; set; }

    public DateOnly? NextStatementDate { get; set; }

    public int? Replaces { get; set; }

    public string? Backend { get; set; }

    public int Missing { get; set; }
}

/// <summary>A context over channels.Feed as the table has it. Each subclass changes one thing.</summary>
public abstract class MadeUpFeedContext<TSelf>(DbContextOptions<TSelf> options) : DbContext(options)
    where TSelf : DbContext
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<MadeUpFeed>(feed =>
        {
            feed.ToTable("Feed", "channels");
            feed.HasKey(row => row.FeedId);
            feed.Property(row => row.AccountNumber).HasMaxLength(19).UseCollation(Columns.BinaryCollation);
            feed.Property(row => row.Currency).HasColumnType("char(3)").HasMaxLength(3).IsFixedLength().IsUnicode(false).UseCollation(Columns.BinaryCollation);
            feed.Property(row => row.StartedBy).HasMaxLength(35).UseCollation(Columns.BinaryCollation);
            feed.Property(row => row.IntakePosition).HasMaxLength(200).UseCollation(Columns.BinaryCollation);
            feed.Property(row => row.LastStatementBalance).HasPrecision(19, 4);
            feed.Property(row => row.StopReason).HasMaxLength(30).UseCollation(Columns.BinaryCollation);
            feed.Property(row => row.StopItemBackend).HasMaxLength(20).UseCollation(Columns.BinaryCollation);
            feed.Property(row => row.StopItemId).HasMaxLength(100).UseCollation(Columns.BinaryCollation);
            feed.Property(row => row.Backend).HasMaxLength(20).UseCollation(Columns.BinaryCollation);
            feed.Ignore(row => row.Missing);
            feed.Ignore(row => row.MarkedCurrency);
            Vary(feed);
        });

    protected virtual void Vary(EntityTypeBuilder<MadeUpFeed> feed)
    {
    }
}

public sealed class SoundFeedContext(DbContextOptions<SoundFeedContext> options) : MadeUpFeedContext<SoundFeedContext>(options);

public sealed class MissingColumnContext(DbContextOptions<MissingColumnContext> options) : MadeUpFeedContext<MissingColumnContext>(options)
{
    protected override void Vary(EntityTypeBuilder<MadeUpFeed> feed) => feed.Property(row => row.Missing);
}

public sealed class NvarcharCurrencyContext(DbContextOptions<NvarcharCurrencyContext> options) : MadeUpFeedContext<NvarcharCurrencyContext>(options)
{
    protected override void Vary(EntityTypeBuilder<MadeUpFeed> feed) =>
        feed.Property(row => row.Currency).HasColumnType("nvarchar(3)").IsFixedLength(false).IsUnicode();
}

public sealed class LongerAccountNumberContext(DbContextOptions<LongerAccountNumberContext> options) : MadeUpFeedContext<LongerAccountNumberContext>(options)
{
    protected override void Vary(EntityTypeBuilder<MadeUpFeed> feed) => feed.Property(row => row.AccountNumber).HasMaxLength(20);
}

public sealed class RequiredPositionContext(DbContextOptions<RequiredPositionContext> options) : MadeUpFeedContext<RequiredPositionContext>(options)
{
    protected override void Vary(EntityTypeBuilder<MadeUpFeed> feed) => feed.Property(row => row.IntakePosition).IsRequired();
}

public sealed class NarrowBalanceContext(DbContextOptions<NarrowBalanceContext> options) : MadeUpFeedContext<NarrowBalanceContext>(options)
{
    protected override void Vary(EntityTypeBuilder<MadeUpFeed> feed) => feed.Property(row => row.LastStatementBalance).HasPrecision(18, 2);
}

public sealed class NoServingLimitContext(DbContextOptions<NoServingLimitContext> options) : MadeUpFeedContext<NoServingLimitContext>(options)
{
    protected override void Vary(EntityTypeBuilder<MadeUpFeed> feed) => feed.Ignore(row => row.ServingLimit);
}

public sealed class AccountNumberKeyContext(DbContextOptions<AccountNumberKeyContext> options) : MadeUpFeedContext<AccountNumberKeyContext>(options)
{
    protected override void Vary(EntityTypeBuilder<MadeUpFeed> feed) => feed.HasKey(row => row.AccountNumber);
}

public sealed class NothingTableContext(DbContextOptions<NothingTableContext> options) : MadeUpFeedContext<NothingTableContext>(options)
{
    protected override void Vary(EntityTypeBuilder<MadeUpFeed> feed) => feed.ToTable("Nothing", "channels");
}

public sealed class AmountOnSequenceContext(DbContextOptions<AmountOnSequenceContext> options) : MadeUpFeedContext<AmountOnSequenceContext>(options)
{
    protected override void Vary(EntityTypeBuilder<MadeUpFeed> feed)
    {
        feed.Ignore(row => row.LastSequenceNumber);
        feed.Amount("LastSequenceNumber", nameof(MadeUpFeed.MarkedAmount), nameof(MadeUpFeed.Currency));
    }
}

/// <summary>A model that maps an unrounded amount to the decimal(19,4) column of a balance.</summary>
public sealed class UnroundedOnBalanceContext(DbContextOptions<UnroundedOnBalanceContext> options) : MadeUpFeedContext<UnroundedOnBalanceContext>(options)
{
    protected override void Vary(EntityTypeBuilder<MadeUpFeed> feed)
    {
        feed.Ignore(row => row.LastStatementBalance);
        feed.Unrounded("LastStatementBalance", nameof(MadeUpFeed.MarkedAmount), nameof(MadeUpFeed.Currency));
    }
}

public sealed class CurrencyOnAccountNumberContext(DbContextOptions<CurrencyOnAccountNumberContext> options) : MadeUpFeedContext<CurrencyOnAccountNumberContext>(options)
{
    protected override void Vary(EntityTypeBuilder<MadeUpFeed> feed)
    {
        feed.Ignore(row => row.AccountNumber);
        feed.Property(row => row.MarkedCurrency!).HasColumnName("AccountNumber").AsCurrency();
    }
}

/// <summary>A context with no constructor the model test can use.</summary>
public sealed class NoUsableConstructorContext(string name, int number) : DbContext
{
    public string Name { get; } = name;

    public int Number { get; } = number;
}

/// <summary>A row of core.Withholding, in plain types (PE4 R3).</summary>
public sealed class MadeUpWithholding
{
    public long InterestPaymentId { get; set; }

    public long AccountId { get; set; }

    public string Currency { get; set; } = string.Empty;

    public string CustomerNumber { get; set; } = string.Empty;

    public int? TaxDataNumber { get; set; }

    public string Treatment { get; set; } = string.Empty;

    public decimal? Rate { get; set; }

    public decimal Amount { get; set; }

    public long? PostingId { get; set; }
}

/// <summary>A context over core.Withholding as the table has it, but for its tax rate, which is mapped as the annual rate of a tier is.</summary>
public sealed class TaxRateAsAnAnnualRateContext(DbContextOptions<TaxRateAsAnAnnualRateContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<MadeUpWithholding>(withholding =>
        {
            withholding.ToTable("Withholding", "core");
            withholding.HasKey(row => row.InterestPaymentId);
            withholding.Property(row => row.InterestPaymentId).ValueGeneratedNever();
            withholding.Property(row => row.Currency).HasColumnType("char(3)").HasMaxLength(3).IsFixedLength().IsUnicode(false).UseCollation(Columns.BinaryCollation);
            withholding.Property(row => row.CustomerNumber).HasMaxLength(7).UseCollation(Columns.BinaryCollation);
            withholding.Property(row => row.Treatment).HasMaxLength(12).UseCollation(Columns.BinaryCollation);
            withholding.Property(row => row.Rate).HasPrecision(7, 4);
            withholding.Property(row => row.Amount).HasPrecision(19, 4);
        });
}
