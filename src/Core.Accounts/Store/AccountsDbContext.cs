using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Core.Accounts.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Store;

/// <summary>
/// The context of the store of Core.Accounts (CL2 R4, CL7 R4, CL5 R4, CL6 R3, MG3 R3): the three tables of <c>0016_customers_and_accounts.sql</c>, the one
/// of <c>0017_kept_balances.sql</c>, the five of <c>0018_holds_freezes_and_states.sql</c>, the one of <c>0019_proof_runs.sql</c> and the two of <c>0031_taken_on.sql</c> in the
/// module schema <c>core</c>, and no other: none of the ledger, and none of the products. It is made through Platform, from <c>ConnectionStrings:Core</c>.
/// </summary>
public sealed class AccountsDbContext(DbContextOptions<AccountsDbContext> options) : DbContext(options)
{
    public const string Schema = "core";

    /// <summary>The units of a stated reason: two for each of its characters at most.</summary>
    private const int Reason = 280;

    public DbSet<NumberSeriesRecord> NumberSeries => Set<NumberSeriesRecord>();

    public DbSet<CustomerRecord> Customers => Set<CustomerRecord>();

    public DbSet<CustomerTakenOnRecord> CustomersTakenOn => Set<CustomerTakenOnRecord>();

    public DbSet<AccountRecord> Accounts => Set<AccountRecord>();

    public DbSet<AccountTakenOnRecord> AccountsTakenOn => Set<AccountTakenOnRecord>();

    public DbSet<AccountBalanceRecord> AccountBalances => Set<AccountBalanceRecord>();

    public DbSet<HoldRecord> Holds => Set<HoldRecord>();

    public DbSet<HoldReleaseRecord> HoldReleases => Set<HoldReleaseRecord>();

    public DbSet<AccountFreezeRecord> AccountFreezes => Set<AccountFreezeRecord>();

    public DbSet<AccountFreezeLiftRecord> AccountFreezeLifts => Set<AccountFreezeLiftRecord>();

    public DbSet<AccountStateChangeRecord> AccountStateChanges => Set<AccountStateChangeRecord>();

    public DbSet<ProofRunRecord> ProofRuns => Set<ProofRunRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<NumberSeriesRecord>(Series);
        modelBuilder.Entity<CustomerRecord>(Customer);
        modelBuilder.Entity<CustomerTakenOnRecord>(CustomerTakenOn);
        modelBuilder.Entity<AccountRecord>(Account);
        modelBuilder.Entity<AccountTakenOnRecord>(AccountTakenOn);
        modelBuilder.Entity<AccountBalanceRecord>(AccountBalance);
        modelBuilder.Entity<HoldRecord>(Hold);
        modelBuilder.Entity<HoldReleaseRecord>(HoldRelease);
        modelBuilder.Entity<AccountFreezeRecord>(AccountFreeze);
        modelBuilder.Entity<AccountFreezeLiftRecord>(AccountFreezeLift);
        modelBuilder.Entity<AccountStateChangeRecord>(AccountStateChange);
        modelBuilder.Entity<ProofRunRecord>(ProofRun);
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

    private static void CustomerTakenOn(EntityTypeBuilder<CustomerTakenOnRecord> takenOn)
    {
        takenOn.ToTable("CustomerTakenOn", Schema);
        takenOn.HasKey(row => row.CustomerNumber);
        Text(takenOn.Property(row => row.CustomerNumber).ValueGeneratedNever(), 7);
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
        Text(account.Property(row => row.ProductCode), 20);
        account.Property(row => row.OpenedOn).AsBusinessDate();
        Text(account.Property(row => row.OpenedBy), 35);
        account.Property(row => row.OpenedAt).AsInstant();
        Text(account.Property(row => row.RequestId), 35);
    }

    private static void AccountTakenOn(EntityTypeBuilder<AccountTakenOnRecord> takenOn)
    {
        takenOn.ToTable("AccountTakenOn", Schema);
        takenOn.HasKey(row => row.AccountId);
        takenOn.Property(row => row.AccountId).ValueGeneratedNever();
        takenOn.Property(row => row.AsAt).AsBusinessDate();
        takenOn.Property(row => row.OpenedOn).AsBusinessDate().ValueGeneratedOnAddOrUpdate();
        takenOn.Property(row => row.FirstOpenedOn).AsBusinessDate();
        takenOn.Property(row => row.UnusedSince).AsBusinessDate();
    }

    private static void AccountBalance(EntityTypeBuilder<AccountBalanceRecord> balance)
    {
        balance.ToTable("AccountBalance", Schema);
        balance.HasKey(row => row.AccountId);
        balance.Property(row => row.AccountId).ValueGeneratedNever();
        balance.Property(row => row.Currency).AsCurrency();
        balance.Amount(nameof(AccountBalanceRecord.KeptBalance), "_keptBalance", nameof(AccountBalanceRecord.Currency));
        balance.Amount(nameof(AccountBalanceRecord.AmountOnHold), "_amountOnHold", nameof(AccountBalanceRecord.Currency));
        State(balance.Property(row => row.AccountState));
        Text(balance.Property(row => row.FreezeBlocks).HasConversion(blocks => StoreWords.Of(blocks!.Value), word => StoreWords.FreezeBlocksOf(word)), 11);
        balance.Property(row => row.UnusedSince).AsBusinessDate();
    }

    private static void Hold(EntityTypeBuilder<HoldRecord> hold)
    {
        hold.ToTable("Hold", Schema);
        hold.HasKey(row => row.HoldId);
        hold.Property(row => row.HoldId).UseIdentityColumn();
        hold.Property(row => row.Currency).AsCurrency();
        hold.Amount(nameof(HoldRecord.Amount), "_amount", nameof(HoldRecord.Currency));
        hold.Property(row => row.Reason).HasMaxLength(Reason);
        hold.Property(row => row.PlacedOn).AsBusinessDate();
        Text(hold.Property(row => row.PlacedBy), 35);
        hold.Property(row => row.PlacedAt).AsInstant();
        Text(hold.Property(row => row.RequestId), 35);
    }

    private static void HoldRelease(EntityTypeBuilder<HoldReleaseRecord> release)
    {
        release.ToTable("HoldRelease", Schema);
        release.HasKey(row => row.HoldId);
        release.Property(row => row.HoldId).ValueGeneratedNever();
        release.Property(row => row.Reason).HasMaxLength(Reason);
        release.Property(row => row.ReleasedOn).AsBusinessDate();
        Text(release.Property(row => row.ReleasedBy), 35);
        release.Property(row => row.ReleasedAt).AsInstant();
    }

    private static void AccountFreeze(EntityTypeBuilder<AccountFreezeRecord> freeze)
    {
        freeze.ToTable("AccountFreeze", Schema);
        freeze.HasKey(row => row.AccountFreezeId);
        freeze.Property(row => row.AccountFreezeId).UseIdentityColumn();
        Text(freeze.Property(row => row.Blocks).HasConversion(blocks => StoreWords.Of(blocks), word => StoreWords.FreezeBlocksOf(word)), 11);
        freeze.Property(row => row.Reason).HasMaxLength(Reason);
        freeze.Property(row => row.PlacedOn).AsBusinessDate();
        Text(freeze.Property(row => row.PlacedBy), 35);
        freeze.Property(row => row.PlacedAt).AsInstant();
        Text(freeze.Property(row => row.RequestId), 35);
    }

    private static void AccountFreezeLift(EntityTypeBuilder<AccountFreezeLiftRecord> lift)
    {
        lift.ToTable("AccountFreezeLift", Schema);
        lift.HasKey(row => row.AccountFreezeId);
        lift.Property(row => row.AccountFreezeId).ValueGeneratedNever();
        lift.Property(row => row.Reason).HasMaxLength(Reason);
        lift.Property(row => row.LiftedOn).AsBusinessDate();
        Text(lift.Property(row => row.LiftedBy), 35);
        lift.Property(row => row.LiftedAt).AsInstant();
    }

    private static void AccountStateChange(EntityTypeBuilder<AccountStateChangeRecord> change)
    {
        change.ToTable("AccountStateChange", Schema);
        change.HasKey(row => row.AccountStateChangeId);
        change.Property(row => row.AccountStateChangeId).UseIdentityColumn();
        State(change.Property(row => row.FromState));
        State(change.Property(row => row.ToState));
        change.Property(row => row.Reason).HasMaxLength(Reason);
        change.Property(row => row.ChangedOn).AsBusinessDate();
        Text(change.Property(row => row.ChangedBy), 35);
        change.Property(row => row.ChangedAt).AsInstant();
        Text(change.Property(row => row.RequestId), 35);
    }

    private static void ProofRun(EntityTypeBuilder<ProofRunRecord> run)
    {
        run.ToTable("ProofRun", Schema);
        run.HasKey(row => row.ProofRunId);
        run.Property(row => row.ProofRunId).UseIdentityColumn();
        Text(run.Property(row => row.RequestId), 35);
        run.Property(row => row.RunOn).AsBusinessDate();
        Text(run.Property(row => row.Books).HasConversion(books => StoreWords.Of(books), word => StoreWords.ProvedBooksOf(word)), 6);
        Text(run.Property(row => row.RunBy), 35);
        run.Property(row => row.RunAt).AsInstant();
    }

    private static void State(PropertyBuilder<AccountState> state) =>
        Text(state.HasConversion(its => StoreWords.Of(its), word => StoreWords.AccountStateOf(word)), 7);

    /// <summary>Text that is matched exactly is in the binary collation. The name of a customer and a stated reason are not: nothing matches them.</summary>
    private static void Text<T>(PropertyBuilder<T> property, int length) =>
        property.HasMaxLength(length).UseCollation(Columns.BinaryCollation);
}
