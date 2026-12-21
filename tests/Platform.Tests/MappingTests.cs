using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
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
}
