using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Platform.Tests;

/// <summary>CH2 R7: a currency, an amount, a business date and an instant become columns, and come back as they went in.</summary>
public class MappingTests
{
    private static readonly Currency Kwd = Currency.FromCode("KWD");
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly DateTimeOffset Instant = new(2026, 12, 22, 3, 4, 5, TimeSpan.Zero);

    [Test]
    public async Task A_feed_in_KWD_is_read_back_with_its_money_and_its_instant()
    {
        var database = await TestRun.SharedDatabase();
        var account = Store.Account();
        await using (var context = Store.Context(database.Channels))
        {
            context.Feeds.Add(new FeedRow { AccountNumber = account, Currency = Kwd, StartedAt = Instant, LastStatementBalance = Money.Of(1.234m, Kwd) });
            await context.SaveChangesAsync();
        }

        await using var reading = Store.Context(database.Channels);
        var feed = await reading.Feeds.SingleAsync(row => row.AccountNumber == account);

        Assert.That(feed.Currency, Is.EqualTo(Kwd));
        Assert.That(feed.LastStatementBalance, Is.EqualTo(Money.Of(1.234m, Kwd)));
        Assert.That(feed.StartedAt, Is.EqualTo(Instant));
        Assert.That(feed.StartedAt.Offset, Is.EqualTo(TimeSpan.Zero));
    }

    [Test]
    public async Task An_instant_whose_offset_is_not_zero_is_not_written()
    {
        var database = await TestRun.SharedDatabase();
        var account = Store.Account();
        await using var context = Store.Context(database.Channels);
        context.Feeds.Add(new FeedRow
        {
            AccountNumber = account,
            Currency = Nzd,
            StartedAt = new DateTimeOffset(2026, 12, 22, 16, 0, 0, TimeSpan.FromHours(13)),
            LastStatementBalance = Money.Zero(Nzd),
        });

        Assert.That(() => context.SaveChangesAsync(), Throws.Exception);
        Assert.That(await Store.Scalar(database.Channels, "SELECT COUNT(*) FROM channels.Feed WHERE AccountNumber = @a", new SqlParameter("@a", account)), Is.Zero);
    }

    [Test]
    public async Task A_booking_date_is_read_back_as_that_business_date()
    {
        var database = await TestRun.SharedDatabase();
        var account = Store.Account();
        var id = Store.Hex();
        await using (var context = Store.Context(database.Channels))
        {
            var feed = new FeedRow { AccountNumber = account, Currency = Nzd, StartedAt = Instant, LastStatementBalance = Money.Zero(Nzd) };
            context.Feeds.Add(feed);
            await context.SaveChangesAsync();
            context.Entries.Add(new EntryRow
            {
                FeedId = feed.FeedId,
                SequenceNumber = 1,
                EntryId = id,
                Currency = Nzd,
                Amount = Money.Of(10.50m, Nzd),
                StatementBalance = Money.Of(10.50m, Nzd),
                BookingDate = BusinessDate.Of(2026, 12, 5),
                ValueDate = BusinessDate.Of(2026, 12, 3),
                SourceId = "1",
                AppendedAt = Instant,
            });
            await context.SaveChangesAsync();
        }

        await using var reading = Store.Context(database.Channels);
        var entry = await reading.Entries.SingleAsync(row => row.EntryId == id);

        Assert.That(entry.BookingDate, Is.EqualTo(BusinessDate.Of(2026, 12, 5)));
        Assert.That(entry.ValueDate, Is.EqualTo(BusinessDate.Of(2026, 12, 3)));
        Assert.That(entry.Amount, Is.EqualTo(Money.Of(10.50m, Nzd)));
        Assert.That(entry.StatementBalance, Is.EqualTo(Money.Of(10.50m, Nzd)));
    }

    [Test]
    public async Task A_currency_the_table_lacks_fails_when_it_is_read()
    {
        var database = await TestRun.SharedDatabase();
        var account = Store.Account();
        await Store.RawFeed(database.Owner, account, currency: "XXX");

        await using var context = Store.Context(database.Channels);

        Assert.That(() => context.Feeds.SingleAsync(row => row.AccountNumber == account), Throws.Exception);
    }

    [Test]
    public async Task An_amount_its_currency_cannot_hold_fails_when_it_is_read()
    {
        var database = await TestRun.SharedDatabase();
        var account = Store.Account();
        await Store.RawFeed(database.Owner, account, currency: "NZD", balance: 1.005m);

        await using var context = Store.Context(database.Channels);

        Assert.That(() => context.Feeds.SingleAsync(row => row.AccountNumber == account), Throws.Exception);
    }

    [Test]
    public void Money_of_another_currency_is_not_written_into_an_amount()
    {
        var feed = new FeedRow { AccountNumber = Store.Account(), Currency = Nzd };

        Assert.That(() => feed.LastStatementBalance = Money.Of(1m, Kwd), Throws.InvalidOperationException);
    }

    [Test]
    public void The_mapping_marks_each_of_its_columns()
    {
        using var context = Store.Context("Server=nowhere.invalid;Database=None;User ID=none;Password=none");
        var feed = context.Model.FindEntityType(typeof(FeedRow))!;
        var entry = context.Model.FindEntityType(typeof(EntryRow))!;

        Assert.That(feed.FindProperty(nameof(FeedRow.Currency))!.FindAnnotation(Columns.Annotation)?.Value, Is.EqualTo(Columns.CurrencyKind));
        Assert.That(feed.FindProperty("_lastStatementBalance")!.FindAnnotation(Columns.Annotation)?.Value, Is.EqualTo(Columns.AmountKind));
        Assert.That(feed.FindProperty(nameof(FeedRow.StartedAt))!.FindAnnotation(Columns.Annotation)?.Value, Is.EqualTo(Columns.InstantKind));
        Assert.That(entry.FindProperty(nameof(EntryRow.BookingDate))!.FindAnnotation(Columns.Annotation)?.Value, Is.EqualTo(Columns.BusinessDateKind));
    }

    [Test]
    public void An_amount_and_a_currency_that_may_be_absent_are_columns_that_may_be_null()
    {
        using var context = new OptionalContext(ModuleDatabase.Options<OptionalContext>("Server=nowhere.invalid;Database=None;User ID=none;Password=none", null));
        IEntityType? row = null;
        Assert.That(() => row = context.Model.FindEntityType(typeof(OptionalRow)), Throws.Nothing);

        var (amount, currency) = (row!.FindProperty("_amount")!, row.FindProperty(nameof(OptionalRow.Currency))!);
        Assert.That((amount.IsNullable, amount.GetColumnName(), amount.GetColumnType()), Is.EqualTo((true, "Amount", "decimal(19,4)")));
        Assert.That((currency.IsNullable, currency.GetColumnType()), Is.EqualTo((true, "char(3)")));
        Assert.That(amount.FindAnnotation(Columns.Annotation)?.Value, Is.EqualTo(Columns.AmountKind));
        Assert.That(amount.FindAnnotation(Columns.CurrencyOfAmount)?.Value, Is.EqualTo(nameof(OptionalRow.Currency)));
        Assert.That(currency.FindAnnotation(Columns.Annotation)?.Value, Is.EqualTo(Columns.CurrencyKind));
        Assert.That(row.FindProperty(nameof(OptionalRow.Amount)), Is.Null, "the money itself is not mapped");
    }

    [Test]
    public async Task An_amount_that_is_absent_is_read_as_none_and_one_that_is_there_is_held_to_its_currency()
    {
        var store = (await TestRun.SharedDatabase()).Channels;

        OptionalRow? absent = null;
        Assert.That(async () => absent = await Read(null, null), Throws.Nothing);
        Assert.That((absent!.Amount, absent.Currency), Is.EqualTo(((Money?)null, (Currency?)null)));
        Assert.That((await Read("10.50", "NZD")).Amount, Is.EqualTo(Money.Of(10.50m, Nzd)));
        Assert.That(() => Read("10.505", "NZD"), Throws.InvalidOperationException.With.Message.Contains("NZD"));

        async Task<OptionalRow> Read(string? amount, string? currency)
        {
            await using var context = new OptionalContext(ModuleDatabase.Options<OptionalContext>(store, null));
            return await context.Set<OptionalRow>()
                .FromSql($"SELECT 1 AS Id, CAST({amount} AS decimal(19,4)) AS Amount, CAST({currency} AS char(3)) AS Currency")
                .SingleAsync();
        }
    }

    [TestCase("0.19407100", "NZD")]
    [TestCase("-0.00500000", "NZD")]
    [TestCase("2.73972603", "JPY")]
    [TestCase("999999999999999.99999999", "KWD")]
    [TestCase("0.00000000", "USD")]
    public async Task An_unrounded_amount_is_written_and_read_back_with_the_currency_of_its_row(string amount, string code)
    {
        var currency = Currency.FromCode(code);
        var unrounded = UnroundedAmount.FromCalculation(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), currency);
        await using var context = new UnroundedContext(ModuleDatabase.Options<UnroundedContext>((await TestRun.SharedDatabase()).Channels, null));
        await context.Database.OpenConnectionAsync();
        await context.Database.ExecuteSqlRawAsync(
            "CREATE TABLE #Unrounded (Id int NOT NULL PRIMARY KEY, Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL, Amount decimal(23,8) NOT NULL)");

        context.Add(new UnroundedRow { Id = 1, Currency = currency, Amount = unrounded });
        await context.SaveChangesAsync();

        Assert.That((await context.Set<UnroundedRow>().AsNoTracking().SingleAsync()).Amount, Is.EqualTo(unrounded));
        Assert.That(await context.Database.SqlQueryRaw<string>("SELECT CONVERT(varchar(30), Amount) AS Value FROM #Unrounded").SingleAsync(), Is.EqualTo(amount));
    }

    [Test]
    public void An_unrounded_amount_is_marked_and_one_of_another_currency_is_not_written()
    {
        using var context = new UnroundedContext(ModuleDatabase.Options<UnroundedContext>("Server=nowhere.invalid;Database=None;User ID=none;Password=none", null));
        IEntityType? row = null;
        Assert.That(() => row = context.Model.FindEntityType(typeof(UnroundedRow)), Throws.Nothing);

        var amount = row!.FindProperty("_amount")!;
        Assert.That((amount.IsNullable, amount.GetColumnName(), amount.GetColumnType()), Is.EqualTo((false, "Amount", "decimal(23,8)")));
        Assert.That((amount.GetPrecision(), amount.GetScale()), Is.EqualTo(((int?)23, (int?)8)));
        Assert.That(amount.FindAnnotation(Columns.Annotation)?.Value, Is.EqualTo(Columns.UnroundedAmountKind));
        Assert.That(amount.FindAnnotation(Columns.CurrencyOfAmount)?.Value, Is.EqualTo(nameof(UnroundedRow.Currency)));
        Assert.That(row.FindProperty(nameof(UnroundedRow.Amount)), Is.Null, "the unrounded amount itself is not mapped");
        Assert.That(() => new UnroundedRow { Currency = Nzd, Amount = UnroundedAmount.Zero(Kwd) }, Throws.InvalidOperationException);
    }

    /// <summary>A row with an unrounded amount, in a table that a test makes for its own connection.</summary>
    private sealed class UnroundedRow
    {
        private decimal _amount;

        public int Id { get; set; }

        public required Currency Currency { get; set; }

        public UnroundedAmount Amount
        {
            get => UnroundedAmount.FromCalculation(_amount, Currency);
            set => _amount = Columns.AmountOf(value, Currency);
        }
    }

    private sealed class UnroundedContext(DbContextOptions<UnroundedContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<UnroundedRow>(row =>
        {
            row.ToTable("#Unrounded");
            row.HasKey(of => of.Id);
            row.Property(of => of.Id).ValueGeneratedNever();
            row.Property(of => of.Currency).AsCurrency();
            row.Unrounded("Amount", "_amount", nameof(UnroundedRow.Currency));
        });
    }

    /// <summary>A row whose amount and currency may be absent. No table of the database has it: a test reads the model, or a row it spells out.</summary>
    private sealed class OptionalRow
    {
        private decimal? _amount;

        public int Id { get; set; }

        public Currency? Currency { get; set; }

        public Money? Amount
        {
            get => _amount is { } amount ? Money.Of(amount, Currency!) : null;
            set => _amount = value?.Amount;
        }
    }

    private sealed class OptionalContext(DbContextOptions<OptionalContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<OptionalRow>(row =>
        {
            row.ToTable("Optional", "none");
            row.HasKey(of => of.Id);
            row.Property(of => of.Currency!).AsCurrency();
            row.OptionalAmount("Amount", "_amount", nameof(OptionalRow.Currency));
        });
    }
}
