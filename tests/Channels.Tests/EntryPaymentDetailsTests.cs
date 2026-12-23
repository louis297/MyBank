using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH4 R29, CH10 R26: what the database keeps of the payment behind a statement entry, whatever the code does. Each test is
/// connected as the module login and writes its rows itself.
/// </summary>
public class EntryPaymentDetailsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int UniqueIndexBroken = 2601;

    [Test]
    public async Task An_entry_is_inserted_with_the_five_columns_and_with_none()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var (_, feedId) = await StartedFeed(store);
        var reference = Reference();

        Assert.That(await ErrorOf(store, Entry(feedId, 1, reference, "pay-1", "Harbour Supplies Ltd", "06-0501-0987654-001", "Order 88")), Is.Null);
        Assert.That(await ErrorOf(store, Entry(feedId, 2)), Is.Null);
        Assert.That(await ErrorOf(store, Entry(feedId, 3)), Is.Null, "two entries with no booking reference");

        var entries = await Entries(store, feedId);
        Assert.That(
            entries.Select(entry => (entry.BookingReference, entry.EndToEndId, entry.CounterpartyName, entry.CounterpartyAccount, entry.Reference)),
            Is.EqualTo(new (string?, string?, string?, string?, string?)[]
            {
                (reference, "pay-1", "Harbour Supplies Ltd", "06-0501-0987654-001", "Order 88"), (null, null, null, null, null), (null, null, null, null, null),
            }));
    }

    [Test]
    public async Task A_booking_reference_is_on_one_entry_of_a_feed_at_most_and_may_be_on_an_entry_of_another()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var (_, feedId) = await StartedFeed(store);
        var (_, other) = await StartedFeed(store);
        var reference = Reference();
        Assert.That(await ErrorOf(store, Entry(feedId, 1, reference, "pay-1")), Is.Null);

        Assert.That(await ErrorOf(store, Entry(feedId, 2, reference, "pay-1")), Is.EqualTo(UniqueIndexBroken));
        Assert.That(await ErrorOf(store, Entry(other, 1, reference, "pay-1")), Is.Null, "the entry of another feed");
    }

    [Test]
    public async Task A_counterparty_has_a_name_and_an_account_and_nothing_is_there_without_a_booking_reference()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var (_, feedId) = await StartedFeed(store);

        Assert.That(await ErrorOf(store, Entry(feedId, 1, Reference(), "pay-1", counterpartyName: "Harbour Supplies Ltd")), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(store, Entry(feedId, 1, Reference(), "pay-1", counterpartyAccount: "06-0501-0987654-001")), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(store, Entry(feedId, 1, endToEndId: "pay-1")), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(store, Entry(feedId, 1, reference: "Order 88")), Is.EqualTo(ConstraintBroken));
    }

    [Test]
    public async Task What_an_entry_carries_is_never_changed()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var (_, feedId) = await StartedFeed(store);
        Assert.That(await ErrorOf(store, Entry(feedId, 1, Reference(), "pay-1")), Is.Null);

        Assert.That(await ErrorOf(store, $"UPDATE channels.StatementEntry SET EndToEndId = N'pay-2' WHERE FeedId = {feedId}"), Is.EqualTo(PermissionDenied));
    }

    /// <summary>CH5 R28: a return reason is on the entry of a credit that sends a payment back, and on no other.</summary>
    [Test]
    public async Task A_return_reason_is_on_an_entry_of_a_movement_with_a_booking_reference_that_returns_another()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var (_, feedId) = await StartedFeed(store);
        Assert.That(await ErrorOf(store, Entry(feedId, 1, Reference(), "pay-1")), Is.Null);
        var debit = (await Entries(store, feedId)).Single().EntryId;

        Assert.That(await ErrorOf(store, Credit(feedId, 2, "movement", debit, Reference(), "AC04")), Is.Null);
        Assert.That((await Entries(store, feedId)).Select(entry => (entry.ReturnOf, entry.ReturnReason)), Is.EqualTo(new[] { (null, null), ((string?)debit, (string?)"AC04") }));

        Assert.Multiple(async () =>
        {
            Assert.That(await ErrorOf(store, Credit(feedId, 3, "movement", returnOf: null, Reference(), "AC04")), Is.EqualTo(ConstraintBroken), "it returns none");
            Assert.That(await ErrorOf(store, Credit(feedId, 4, "movement", debit, bookingReference: null, "AC04")), Is.EqualTo(ConstraintBroken), "it has no booking reference");
            Assert.That(await ErrorOf(store, Credit(feedId, 5, "undoing", debit, Reference(), "AC04")), Is.EqualTo(ConstraintBroken), "it is made from an undoing");
            Assert.That(await ErrorOf(store, Credit(feedId, 6, "movement", debit, Reference(), "")), Is.EqualTo(ConstraintBroken), "it is empty");
        });
    }

    private static string Credit(int feedId, int number, string madeFrom, string? returnOf, string? bookingReference, string returnReason) =>
        "INSERT INTO channels.StatementEntry (FeedId, SequenceNumber, EntryId, MadeFrom, Direction, Amount, Currency, StatementBalance, BookingDate, ValueDate, Kind, SourceBackend, SourceId, AppendedAt, "
        + "ReturnOf, BookingReference, ReturnReason) "
        + $"VALUES ({feedId}, {number}, N'{RandomNumberGenerator.GetHexString(32, lowercase: true)}', N'{madeFrom}', N'credit', 600.00, 'NZD', 0.00, '2026-12-06', '2026-12-06', N'ordinary', N'canned', N'S{number}', '2026-12-22T09:30:00+00:00', "
        + $"{Text(returnOf)}, {Text(bookingReference)}, {Text(returnReason)})";

    private static string Reference() => "MB-" + RandomNumberGenerator.GetHexString(32, lowercase: true);

    private static string Entry(
        int feedId, int number, string? bookingReference = null, string? endToEndId = null, string? counterpartyName = null, string? counterpartyAccount = null, string? reference = null) =>
        "INSERT INTO channels.StatementEntry (FeedId, SequenceNumber, EntryId, MadeFrom, Direction, Amount, Currency, StatementBalance, BookingDate, ValueDate, Kind, SourceBackend, SourceId, AppendedAt, "
        + "BookingReference, EndToEndId, CounterpartyName, CounterpartyAccount, Reference) "
        + $"VALUES ({feedId}, {number}, N'{RandomNumberGenerator.GetHexString(32, lowercase: true)}', N'movement', N'debit', 600.00, 'NZD', -600.00, '2026-12-06', '2026-12-06', N'ordinary', N'canned', N'S{number}', '2026-12-22T09:30:00+00:00', "
        + $"{Text(bookingReference)}, {Text(endToEndId)}, {Text(counterpartyName)}, {Text(counterpartyAccount)}, {Text(reference)})";

    private static string Text(string? value) => value is null ? "NULL" : $"N'{value}'";

    /// <summary>The number of the error that SQL Server gives for the statement, or null when it gives none.</summary>
    private static async Task<int?> ErrorOf(string connectionString, string statement)
    {
        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = new SqlCommand(statement, connection);
            await command.ExecuteNonQueryAsync();
            return null;
        }
        catch (SqlException error)
        {
            return error.Number;
        }
    }
}
