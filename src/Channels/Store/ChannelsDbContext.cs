using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Platform;

namespace MyBank.Channels.Store;

/// <summary>
/// The context of the channel store (CH2 R10, CH3 R27, CH4 R29): the three tables of <c>0002_channel_store.sql</c>, with
/// the columns that <c>0005_entry_payment_details.sql</c> adds, the two of <c>0003_corporate_customers.sql</c>, that of
/// <c>0009_credentials.sql</c> (CH7 R23), that of <c>0010_statement_days.sql</c> with the two columns it adds (CH8 R20), and
/// the four of <c>0012_withdrawals_and_business_dates.sql</c> with the three columns it adds (CH10 R42), and the one of
/// <c>0034_feed_backend_and_carry_overs.sql</c> with the column it adds (CO2 R28), in the module schema <c>channels</c>, and no other. It is made through Platform, from <c>ConnectionStrings:Channels</c> (R6).
/// </summary>
public sealed class ChannelsDbContext(DbContextOptions<ChannelsDbContext> options) : DbContext(options)
{
    public const string Schema = "channels";

    public DbSet<FeedRecord> Feeds => Set<FeedRecord>();

    public DbSet<StatementEntryRecord> StatementEntries => Set<StatementEntryRecord>();

    public DbSet<BackendBalanceCheckRecord> BackendBalanceChecks => Set<BackendBalanceCheckRecord>();

    public DbSet<StatementDayRecord> StatementDays => Set<StatementDayRecord>();

    public DbSet<CorporateCustomerRecord> CorporateCustomers => Set<CorporateCustomerRecord>();

    public DbSet<CorporateCustomerAccountRecord> CorporateCustomerAccounts => Set<CorporateCustomerAccountRecord>();

    public DbSet<CredentialRecord> Credentials => Set<CredentialRecord>();

    public DbSet<FeedWithdrawalRecord> FeedWithdrawals => Set<FeedWithdrawalRecord>();

    public DbSet<AccountWithdrawalRecord> AccountWithdrawals => Set<AccountWithdrawalRecord>();

    public DbSet<AcceptedBusinessDateRecord> AcceptedBusinessDates => Set<AcceptedBusinessDateRecord>();

    public DbSet<BusinessDateJumpRecord> BusinessDateJumps => Set<BusinessDateJumpRecord>();

    public DbSet<FeedCarryOverRecord> FeedCarryOvers => Set<FeedCarryOverRecord>();

    /// <summary>The feeds that are not withdrawn (CH10 R26). An account has at most one.</summary>
    public IQueryable<FeedRecord> LiveFeeds => Feeds.Where(feed => !FeedWithdrawals.Any(withdrawal => withdrawal.FeedId == feed.FeedId));

    /// <summary>The live feeds that are in another backend than the named one (CO2). A feed with no backend is in none.</summary>
    public IQueryable<FeedRecord> FeedsInAnotherBackend(string backend) => LiveFeeds.Where(feed => feed.Backend != null && feed.Backend != backend);

    /// <summary>The givings that have not ended (CH10 R28). A feed has at most one.</summary>
    public IQueryable<CorporateCustomerAccountRecord> LiveGivings =>
        CorporateCustomerAccounts.Where(giving => !AccountWithdrawals.Any(end => end.GivingId == giving.GivingId));

    /// <summary>The feed's row, under the update lock that every writer of it takes first (CH2 R31), until the transaction ends.</summary>
    public Task<FeedRecord> LockedFeed(int feedId, CancellationToken cancellationToken) =>
        Feeds.FromSql($"SELECT * FROM channels.Feed WITH (UPDLOCK) WHERE FeedId = {feedId}").SingleAsync(cancellationToken);

    /// <summary>
    /// Whether a feed is withdrawn. A transaction that asks holds the lock of the feed's row by then, and asks in a statement of
    /// its own: one that waited for the lock would not see what was written while it waited. A feed that has agreed is never
    /// withdrawn (CH10 R24), so for one that has, nothing is read.
    /// </summary>
    public async Task<bool> IsWithdrawn(FeedRecord feed, CancellationToken cancellationToken) =>
        feed.LastAgreedCheckAt is null && await FeedWithdrawals.AnyAsync(withdrawal => withdrawal.FeedId == feed.FeedId, cancellationToken);

    /// <summary>Whether a giving has ended. A transaction that asks holds the lock of the giving's row by then, and asks in a statement of its own, as above.</summary>
    public Task<bool> HasEnded(CorporateCustomerAccountRecord giving, CancellationToken cancellationToken) =>
        AccountWithdrawals.AnyAsync(end => end.GivingId == giving.GivingId, cancellationToken);

    /// <summary>The jump of the business date that has not ended (CH10 R33), or null when the bank is held at none. A key keeps it at one.</summary>
    public Task<BusinessDateJumpRecord?> OpenJump(CancellationToken cancellationToken) =>
        BusinessDateJumps.SingleOrDefaultAsync(jump => jump.EndedAt == null, cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FeedRecord>(Feed);
        modelBuilder.Entity<StatementEntryRecord>(StatementEntry);
        modelBuilder.Entity<BackendBalanceCheckRecord>(BackendBalanceCheck);
        modelBuilder.Entity<StatementDayRecord>(StatementDay);
        modelBuilder.Entity<CorporateCustomerRecord>(CorporateCustomer);
        modelBuilder.Entity<CorporateCustomerAccountRecord>(CorporateCustomerAccount);
        modelBuilder.Entity<CredentialRecord>(Credential);
        modelBuilder.Entity<FeedWithdrawalRecord>(FeedWithdrawal);
        modelBuilder.Entity<AccountWithdrawalRecord>(AccountWithdrawal);
        modelBuilder.Entity<AcceptedBusinessDateRecord>(AcceptedBusinessDate);
        modelBuilder.Entity<BusinessDateJumpRecord>(BusinessDateJump);
        modelBuilder.Entity<FeedCarryOverRecord>(FeedCarryOver);
    }

    private static void Feed(EntityTypeBuilder<FeedRecord> feed)
    {
        feed.ToTable("Feed", Schema);
        feed.HasKey(row => row.FeedId);
        feed.Property(row => row.FeedId).UseIdentityColumn();
        Text(feed.Property(row => row.AccountNumber), 19);
        feed.Property(row => row.Currency).AsCurrency();
        feed.Property(row => row.StartedAt).AsInstant();
        Text(feed.Property(row => row.StartedBy), 35);
        Text(feed.Property(row => row.IntakePosition), 200);
        feed.Amount("LastStatementBalance", "_lastStatementBalance", nameof(FeedRecord.Currency));
        feed.Property(row => row.StoppedSince).AsInstant();
        Text(feed.Property(row => row.StopReason), 30);
        Text(feed.Property(row => row.StopItemBackend), 20);
        Text(feed.Property(row => row.StopItemId), 100);
        feed.Property(row => row.LastAgreedCheckAt).AsInstant();
        feed.Property(row => row.NextStatementDate).AsBusinessDate();
        Text(feed.Property(row => row.Backend), 20);
    }

    private static void StatementEntry(EntityTypeBuilder<StatementEntryRecord> entry)
    {
        entry.ToTable("StatementEntry", Schema);
        entry.HasKey(row => new { row.FeedId, row.SequenceNumber });
        entry.Property(row => row.SequenceNumber).ValueGeneratedNever();
        Text(entry.Property(row => row.EntryId), 35);
        Text(entry.Property(row => row.MadeFrom), 10);
        Text(entry.Property(row => row.Direction), 6);
        entry.Property(row => row.Currency).AsCurrency();
        entry.Amount("Amount", "_amount", nameof(StatementEntryRecord.Currency));
        entry.Amount("StatementBalance", "_statementBalance", nameof(StatementEntryRecord.Currency));
        entry.Property(row => row.BookingDate).AsBusinessDate();
        entry.Property(row => row.ValueDate).AsBusinessDate();
        Text(entry.Property(row => row.Kind), 20);
        Text(entry.Property(row => row.SourceBackend), 20);
        Text(entry.Property(row => row.SourceId), 100);
        Text(entry.Property(row => row.ReturnOf), 35);
        entry.Property(row => row.AppendedAt).AsInstant();
        Text(entry.Property(row => row.BookingReference), 35);
        Text(entry.Property(row => row.EndToEndId), 35);
        Text(entry.Property(row => row.CounterpartyName), 280);
        Text(entry.Property(row => row.CounterpartyAccount), 68);
        Text(entry.Property(row => row.Reference), 280);
        Text(entry.Property(row => row.ReturnReason), 4);
    }

    private static void BackendBalanceCheck(EntityTypeBuilder<BackendBalanceCheckRecord> check)
    {
        check.ToTable("BackendBalanceCheck", Schema);
        check.HasKey(row => row.CheckId);
        check.Property(row => row.CheckId).UseIdentityColumn();
        check.Property(row => row.Currency).AsCurrency();
        check.Amount("StatementBalance", "_statementBalance", nameof(BackendBalanceCheckRecord.Currency));
        check.Amount("BackendBalance", "_backendBalance", nameof(BackendBalanceCheckRecord.Currency));
        check.Property(row => row.CheckedAt).AsInstant();
        check.Property(row => row.BusinessDate).AsBusinessDate();
    }

    private static void StatementDay(EntityTypeBuilder<StatementDayRecord> day)
    {
        day.ToTable("StatementDay", Schema);
        day.HasKey(row => new { row.FeedId, row.StatementDate });
        day.Property(row => row.StatementDate).AsBusinessDate();
        Text(day.Property(row => row.StatementId), 35);
        day.Property(row => row.Currency).AsCurrency();
        day.Amount("OpeningBalance", "_openingBalance", nameof(StatementDayRecord.Currency));
        day.Amount("ClosingBalance", "_closingBalance", nameof(StatementDayRecord.Currency));
        day.Property(row => row.EndedAt).AsInstant();
    }

    private static void CorporateCustomer(EntityTypeBuilder<CorporateCustomerRecord> customer)
    {
        customer.ToTable("CorporateCustomer", Schema);
        customer.HasKey(row => row.CorporateCustomerId);
        Text(customer.Property(row => row.CorporateCustomerId), 35);
        customer.Property(row => row.MadeAt).AsInstant();
        Text(customer.Property(row => row.MadeBy), 35);
    }

    private static void CorporateCustomerAccount(EntityTypeBuilder<CorporateCustomerAccountRecord> given)
    {
        given.ToTable("CorporateCustomerAccount", Schema);
        given.HasKey(row => row.GivingId);
        given.Property(row => row.GivingId).UseIdentityColumn();
        Text(given.Property(row => row.CorporateCustomerId), 35);
        given.Property(row => row.GivenAt).AsInstant();
        Text(given.Property(row => row.GivenBy), 35);
    }

    private static void Credential(EntityTypeBuilder<CredentialRecord> credential)
    {
        credential.ToTable("Credential", Schema);
        credential.HasKey(row => row.CredentialId);
        Text(credential.Property(row => row.CredentialId), 35);
        Text(credential.Property(row => row.CorporateCustomerId), 35);
        credential.Property(row => row.SecretHash).HasColumnType("binary(32)");
        Text(credential.Property(row => row.RequestId), 35);
        credential.Property(row => row.IssuedAt).AsInstant();
        Text(credential.Property(row => row.IssuedBy), 35);
        credential.Property(row => row.WithdrawnAt).AsInstant();
        Text(credential.Property(row => row.WithdrawnBy), 35);
    }

    private static void FeedWithdrawal(EntityTypeBuilder<FeedWithdrawalRecord> withdrawal)
    {
        withdrawal.ToTable("FeedWithdrawal", Schema);
        withdrawal.HasKey(row => row.FeedId);
        withdrawal.Property(row => row.FeedId).ValueGeneratedNever();
        Text(withdrawal.Property(row => row.AccountNumber), 19);
        Text(withdrawal.Property(row => row.RequestId), 35);
        Text(withdrawal.Property(row => row.Reason), 280);
        withdrawal.Property(row => row.WithdrawnAt).AsInstant();
        Text(withdrawal.Property(row => row.WithdrawnBy), 35);
    }

    private static void AccountWithdrawal(EntityTypeBuilder<AccountWithdrawalRecord> withdrawal)
    {
        withdrawal.ToTable("AccountWithdrawal", Schema);
        withdrawal.HasKey(row => row.GivingId);
        withdrawal.Property(row => row.GivingId).ValueGeneratedNever();
        Text(withdrawal.Property(row => row.RequestId), 35);
        Text(withdrawal.Property(row => row.Reason), 280);
        withdrawal.Property(row => row.WithdrawnAt).AsInstant();
        Text(withdrawal.Property(row => row.WithdrawnBy), 35);
    }

    private static void AcceptedBusinessDate(EntityTypeBuilder<AcceptedBusinessDateRecord> accepted)
    {
        accepted.ToTable("AcceptedBusinessDate", Schema);
        accepted.HasKey(row => row.BusinessDate);
        accepted.Property(row => row.BusinessDate).AsBusinessDate();
        accepted.Property(row => row.AcceptedAt).AsInstant();
        Text(accepted.Property(row => row.ConfirmedBy), 35);
    }

    private static void BusinessDateJump(EntityTypeBuilder<BusinessDateJumpRecord> jump)
    {
        jump.ToTable("BusinessDateJump", Schema);
        jump.HasKey(row => row.JumpId);
        jump.Property(row => row.JumpId).UseIdentityColumn();
        jump.Property(row => row.FromDate).AsBusinessDate();
        jump.Property(row => row.ToDate).AsBusinessDate();
        jump.Property(row => row.SeenAt).AsInstant();
        jump.Property(row => row.EndedAt).AsInstant();
    }

    private static void FeedCarryOver(EntityTypeBuilder<FeedCarryOverRecord> carried)
    {
        carried.ToTable("FeedCarryOver", Schema);
        carried.HasKey(row => new { row.FeedId, row.ToBackend });
        Text(carried.Property(row => row.FromBackend), 20);
        Text(carried.Property(row => row.ToBackend), 20);
        carried.Property(row => row.Currency).AsCurrency();
        carried.Amount("StatementBalance", "_statementBalance", nameof(FeedCarryOverRecord.Currency));
        Text(carried.Property(row => row.PositionLeft), 200);
        Text(carried.Property(row => row.PositionGiven), 200);
        carried.Property(row => row.BusinessDate).AsBusinessDate();
        carried.Property(row => row.CarriedOverAt).AsInstant();
        Text(carried.Property(row => row.CarriedOverBy), 35);
    }

    /// <summary>A text column: nvarchar of its length, matched exactly in the binary collation.</summary>
    private static void Text<T>(PropertyBuilder<T> property, int length) =>
        property.HasMaxLength(length).IsUnicode().UseCollation(Columns.BinaryCollation);
}
