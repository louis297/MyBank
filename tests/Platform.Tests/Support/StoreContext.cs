using Microsoft.EntityFrameworkCore;
using MyBank.Primitives;

namespace MyBank.Platform.Tests.Support;

/// <summary>A context of the tests over two tables of the channel store, mapped through Platform (CH2, test list).</summary>
public sealed class StoreContext(DbContextOptions<StoreContext> options) : DbContext(options)
{
    public DbSet<FeedRow> Feeds => Set<FeedRow>();

    public DbSet<EntryRow> Entries => Set<EntryRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.MapFeed();

        modelBuilder.Entity<EntryRow>(entry =>
        {
            entry.ToTable("StatementEntry", "channels");
            entry.HasKey(row => new { row.FeedId, row.SequenceNumber });
            entry.Property(row => row.Currency).AsCurrency();
            entry.Amount("Amount", "_amount", nameof(EntryRow.Currency));
            entry.Amount("StatementBalance", "_statementBalance", nameof(EntryRow.Currency));
            entry.Property(row => row.BookingDate).AsBusinessDate();
            entry.Property(row => row.ValueDate).AsBusinessDate();
            entry.Property(row => row.AppendedAt).AsInstant();
        });
    }
}

/// <summary>A second context that maps the feed too, as one of another project of the module would (CL1, test list of R3).</summary>
public sealed class OtherContext(DbContextOptions<OtherContext> options) : DbContext(options)
{
    public DbSet<FeedRow> Feeds => Set<FeedRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.MapFeed();
}

internal static class FeedMapping
{
    public static void MapFeed(this ModelBuilder modelBuilder) => modelBuilder.Entity<FeedRow>(feed =>
    {
        feed.ToTable("Feed", "channels");
        feed.HasKey(row => row.FeedId);
        feed.Property(row => row.FeedId).UseIdentityColumn();
        feed.Property(row => row.AccountNumber).HasMaxLength(19).UseCollation(Columns.BinaryCollation);
        feed.Property(row => row.Currency).AsCurrency();
        feed.Property(row => row.StartedAt).AsInstant();
        feed.Property(row => row.StartedBy).HasMaxLength(35).UseCollation(Columns.BinaryCollation);
        feed.Amount("LastStatementBalance", "_lastStatementBalance", nameof(FeedRow.Currency));
    });
}

public sealed class FeedRow
{
    private decimal _lastStatementBalance;

    public int FeedId { get; set; }

    public required string AccountNumber { get; set; }

    public required Currency Currency { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public string StartedBy { get; set; } = "local";

    public long LastSequenceNumber { get; set; }

    public long ServingLimit { get; set; }

    public Money LastStatementBalance
    {
        get => Money.Of(_lastStatementBalance, Currency);
        set => _lastStatementBalance = Columns.AmountOf(value, Currency);
    }
}

public sealed class EntryRow
{
    private decimal _amount;
    private decimal _statementBalance;

    public int FeedId { get; set; }

    public long SequenceNumber { get; set; }

    public required string EntryId { get; set; }

    public string MadeFrom { get; set; } = "movement";

    public string Direction { get; set; } = "credit";

    public required Currency Currency { get; set; }

    public Money Amount
    {
        get => Money.Of(_amount, Currency);
        set => _amount = Columns.AmountOf(value, Currency);
    }

    public Money StatementBalance
    {
        get => Money.Of(_statementBalance, Currency);
        set => _statementBalance = Columns.AmountOf(value, Currency);
    }

    public BusinessDate BookingDate { get; set; }

    public BusinessDate ValueDate { get; set; }

    public string Kind { get; set; } = "ordinary";

    public string SourceBackend { get; set; } = "canned";

    public required string SourceId { get; set; }

    public string? ReturnOf { get; set; }

    public DateTimeOffset AppendedAt { get; set; }
}
