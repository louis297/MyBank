using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Store;

/// <summary>
/// The context of the store of Core.Accounts (CL2 R4, CL7 R4): the three tables of <c>0016_customers_and_accounts.sql</c> and the one of
/// <c>0017_kept_balances.sql</c> in the module schema <c>core</c>, and no other: none of the ledger. It is made through Platform, from
/// <c>ConnectionStrings:Core</c>.
/// </summary>
public sealed class AccountsDbContext(DbContextOptions<AccountsDbContext> options) : DbContext(options)
{
    public const string Schema = "core";

    public DbSet<NumberSeriesRecord> NumberSeries => Set<NumberSeriesRecord>();

    public DbSet<CustomerRecord> Customers => Set<CustomerRecord>();

    public DbSet<AccountRecord> Accounts => Set<AccountRecord>();

    public DbSet<AccountBalanceRecord> AccountBalances => Set<AccountBalanceRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<NumberSeriesRecord>(Series);
        modelBuilder.Entity<CustomerRecord>(Customer);
        modelBuilder.Entity<AccountRecord>(Account);
        modelBuilder.Entity<AccountBalanceRecord>(AccountBalance);
    }

    private static void Series(EntityTypeBuilder<NumberSeriesRecord> series)
    {
        series.ToTable("NumberSeries", Schema);
        series.HasKey(row => row.Series);
        Text(series.Property(row => row.Series).HasConversion(value => StoreWords.Of(value), word => StoreWords.NumberSeriesOf(word)).ValueGeneratedNever(), 8);
    }

    private static void Customer(EntityTypeBuilder<CustomerRecord> customer)
    {
        customer.ToTable("Customer", Schema);
        customer.HasKey(row => row.CustomerNumber);
        Text(customer.Property(row => row.CustomerNumber).ValueGeneratedNever(), 7);
        Text(customer.Property(row => row.CustomerKind).HasConversion(kind => StoreWords.Of(kind), word => StoreWords.CustomerKindOf(word)), 12);
        customer.Property(row => row.Name).HasMaxLength(280);
        customer.Property(row => row.OpenedOn).AsBusinessDate();
        Text(customer.Property(row => row.OpenedBy), 35);
        customer.Property(row => row.OpenedAt).AsInstant();
        Text(customer.Property(row => row.RequestId), 35);
    }

    private static void Account(EntityTypeBuilder<AccountRecord> account)
    {
        account.ToTable("Account", Schema);
        account.HasKey(row => row.AccountId);
        account.Property(row => row.AccountId).UseIdentityColumn();
        Text(account.Property(row => row.AccountNumber), 34);
        Text(account.Property(row => row.CustomerNumber), 7);
        account.Property(row => row.Currency).AsCurrency();
        Text(account.Property(row => row.GlAccountNumber), 20);
        account.Property(row => row.OpenedOn).AsBusinessDate();
        Text(account.Property(row => row.OpenedBy), 35);
        account.Property(row => row.OpenedAt).AsInstant();
        Text(account.Property(row => row.RequestId), 35);
    }

    private static void AccountBalance(EntityTypeBuilder<AccountBalanceRecord> balance)
    {
        balance.ToTable("AccountBalance", Schema);
        balance.HasKey(row => row.AccountId);
        balance.Property(row => row.AccountId).ValueGeneratedNever();
        balance.Property(row => row.Currency).AsCurrency();
        balance.Amount(nameof(AccountBalanceRecord.KeptBalance), "_keptBalance", nameof(AccountBalanceRecord.Currency));
    }

    /// <summary>Text that is matched exactly is in the binary collation. Only the name of a customer is not: nothing matches it.</summary>
    private static void Text<T>(PropertyBuilder<T> property, int length) =>
        property.HasMaxLength(length).UseCollation(Columns.BinaryCollation);
}
