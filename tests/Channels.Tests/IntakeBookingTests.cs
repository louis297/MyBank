using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Intake;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH4 R43 to R45, CH5 R29 to R31 and CH6 R33: intake asks the payments module what it knows of a booking, and copies it onto the
/// entry. The payments module is on the same test database, and the instructions, the inward payments and the returns are
/// recorded through it.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class IntakeBookingTests : IDisposable
{
    private static readonly BookingReference Nobodys = BookingReference.Of(BookingReference.Prefix + new string('0', BookingReference.Digits));

    private readonly CannedBackend _backend = new();
    private readonly ListLogger<IntakeRun> _log = new();
    private string _channels = string.Empty;
    private string _account = string.Empty;
    private int _feedId;
    private PaymentsOfTest _payments = null!;
    private WatchedBookings _bookings = null!;

    [SetUp]
    public async Task StartAFeed()
    {
        var database = await TestRun.SharedDatabase();
        _channels = database.Channels;
        _payments = new PaymentsOfTest(database.Payments);
        (_account, _feedId) = await StartedFeed(_channels);
        _bookings = new WatchedBookings(_payments.Known);
        _backend.Account(_account);
    }

    [TearDown]
    public async Task TheInvariantsHold()
    {
        await Invariants.Hold(_channels, _feedId);
        var entries = await Entries(_channels, _feedId);
        foreach (var entry in entries.Where(entry => entry.BookingReference is not null))
        {
            var known = (await _payments.Known.Of([BookingReference.Of(entry.BookingReference!)], CancellationToken.None)).Single();
            Assert.That(
                (known?.Account.Text, known?.Direction, known?.Amount, known?.EndToEndId, known?.Counterparty.Name, known?.Counterparty.Account, known?.Reference, known?.ReturnReason?.Code),
                Is.EqualTo((_account, StoreWords.DirectionOf(entry.Direction), entry.Amount, entry.EndToEndId, entry.CounterpartyName, entry.CounterpartyAccount, entry.Reference, entry.ReturnReason)),
                "an entry says of its booking what the payments module says");
            Assert.That(
                entries.SingleOrDefault(returned => returned.EntryId == entry.ReturnOf)?.BookingReference, Is.EqualTo(known?.Returns?.Text), "it returns the entry of the booking that its own returns");
        }
    }

    public void Dispose() => _payments?.Dispose();

    [Test]
    public async Task A_movement_with_a_booking_reference_gets_the_details_and_one_with_none_gets_none()
    {
        var booking = await Booked();
        Activity.Credit("1", 1000m).Add(Debit("2", booking));

        Assert.That(await Run(), Is.EqualTo(RunEnd.Done));

        Assert.That((await Entries(_channels, _feedId)).Select(Details), Is.EqualTo(new[]
        {
            (null, null, null, null, null), (booking.Text, "pay-1", "Harbour Supplies Ltd", "06-0501-0987654-001", "Order 88"),
        }));
    }

    [Test]
    public async Task An_instruction_with_no_reference_gives_an_entry_with_a_counterparty_and_no_reference()
    {
        var booking = await Booked(reference: null);
        Activity.Add(Debit("1", booking));

        await Run();

        Assert.That((await Entries(_channels, _feedId)).Select(Details), Is.EqualTo(new[] { (booking.Text, "pay-1", "Harbour Supplies Ltd", "06-0501-0987654-001", (string?)null) }));
    }

    [Test]
    public async Task The_payments_module_is_asked_once_for_a_page_with_no_transaction_open()
    {
        var (first, second) = (await Booked("pay-1"), await Booked("pay-2"));
        Activity.PageSize = 3;
        Activity.Credit("1", 1000m).Add(Debit("2", first)).Add(Debit("3", second)).Credit("4", 1m);
        _bookings.Before = async () =>
        {
            await using var connection = new SqlConnection(_channels);
            await connection.OpenAsync();
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
            await using var read = new SqlCommand("SET LOCK_TIMEOUT 0; SELECT LastSequenceNumber FROM channels.Feed WITH (UPDLOCK) WHERE FeedId = @id", connection, transaction);
            read.Parameters.AddWithValue("@id", _feedId);
            Assert.That(await read.ExecuteScalarAsync(), Is.EqualTo(0L), "nothing of the page is in the store, and nobody holds the feed's row");
        };

        Assert.That(await Run(), Is.EqualTo(RunEnd.Done));

        Assert.That(_bookings.Asked, Has.Count.EqualTo(1), "once for the first page, and not for the second, which has no booking reference");
        Assert.That(_bookings.Asked[0], Is.EquivalentTo(new[] { first, second }));
        Assert.That(await Entries(_channels, _feedId), Has.Count.EqualTo(4));
    }

    [Test]
    public async Task When_the_payments_module_cannot_answer_nothing_changes_and_the_next_run_takes_the_page_in()
    {
        Activity.Credit("1", 1000m).Add(Debit("2", await Booked()));
        _bookings.Before = () => throw new InvalidOperationException("The payments module cannot answer.");

        Assert.That(await RunThatMayThrow(), Is.EqualTo(RunEnd.PaymentsUnreachable));

        Assert.That(await Entries(_channels, _feedId), Is.Empty);
        var feed = await FeedById(_channels, _feedId);
        Assert.That((feed.IntakePosition, feed.StopReason), Is.EqualTo(((string?)null, (string?)null)));
        Assert.That(_log.Entries.Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Warning }));
        Assert.That(_log.Entries.Single().Message, Does.Contain(_account));

        _bookings.Before = null;
        Assert.That(await Run(), Is.EqualTo(RunEnd.Done));
        Assert.That(await Entries(_channels, _feedId), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task An_undoing_of_the_debit_returns_it_and_has_none_of_the_details()
    {
        var booking = await Booked();
        Activity.Add(Debit("1", booking)).Undo("2", undoes: "1");

        await Run();

        var entries = await Entries(_channels, _feedId);
        Assert.That(entries.Select(Details), Is.EqualTo(new[]
        {
            (booking.Text, "pay-1", "Harbour Supplies Ltd", "06-0501-0987654-001", "Order 88"), (null, null, null, null, null),
        }));
        Assert.That((entries[1].Direction, entries[1].ReturnOf), Is.EqualTo(("credit", entries[0].EntryId)));
    }

    [Test]
    public async Task The_same_page_again_appends_nothing()
    {
        Activity.Add(Debit("1", await Booked()));
        await Run();
        var entries = await Entries(_channels, _feedId);
        Assert.That(entries.Single().EndToEndId, Is.EqualTo("pay-1"));

        Activity.Balance = Money.Of(-600m, Currency.FromCode("NZD"));
        Activity.Add(Activity.Items[0]);
        Assert.That(await Run(), Is.EqualTo(RunEnd.Done));

        Assert.That((await Entries(_channels, _feedId)).Select(entry => entry.EntryId), Is.EqualTo(entries.Select(entry => entry.EntryId)));
        Assert.That((await FeedById(_channels, _feedId)).StopReason, Is.Null);
    }

    [Test]
    public async Task The_feed_that_replaces_a_withdrawn_one_takes_its_bookings_in_anew()
    {
        var booking = await Booked();
        Activity.Add(Debit("1", booking));
        Activity.Balance = Money.Of(1m, Currency.FromCode("NZD"));
        await Run();
        var withdrawn = (await Entries(_channels, _feedId)).Single();
        Assert.That((await FeedById(_channels, _feedId)).StopReason, Is.EqualTo("balanceDiffers"));

        await Withdrawn(_channels, _account);
        Activity.Balance = null;
        _feedId = await StartedAgain(_channels, _account);
        Assert.That(await Run(), Is.EqualTo(RunEnd.Done));

        var entry = (await Entries(_channels, _feedId)).Single();
        Assert.That(Details(entry), Is.EqualTo(Details(withdrawn)));
        Assert.That(entry.EndToEndId, Is.EqualTo("pay-1"));
        Assert.That(entry.EntryId, Is.Not.EqualTo(withdrawn.EntryId));
        Assert.That((await FeedById(_channels, _feedId)).ServingLimit, Is.EqualTo(1));

        Activity.Add(Debit("2", booking));
        await AssertStops("itemBookingTwice", "2", entries: 1);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task The_same_movement_with_another_booking_reference_and_with_none_cannot_be_taken_in(bool another)
    {
        Activity.Add(Debit("1", await Booked("pay-1")));
        await Run();
        Activity.Add(Debit("1", another ? await Booked("pay-2") : null));

        await AssertStops("itemChanged", "1", entries: 1);
    }

    [Test]
    public async Task A_booking_reference_that_the_payments_module_does_not_know_stops_the_feed()
    {
        Activity.Credit("1", 1000m).Add(Debit("2", Nobodys));

        await AssertStops("itemBookingUnknown", "2", entries: 0);
    }

    [TestCase(Direction.Credit, 600)]
    [TestCase(Direction.Debit, 600.01)]
    public async Task A_booking_of_another_direction_or_amount_stops_the_feed(Direction direction, decimal amount)
    {
        var booking = await Booked();
        Activity.Credit("1", 1000m).Add(Activity.MovementOf("2", direction, amount, booking: booking));

        await AssertStops("itemBookingDiffers", "2", entries: 0);
    }

    [Test]
    public async Task A_booking_of_another_account_stops_the_feed()
    {
        Activity.Add(Debit("1", await Booked(account: Account())));

        await AssertStops("itemBookingDiffers", "1", entries: 0);
    }

    [Test]
    public async Task A_booking_reference_that_an_entry_has_already_stops_the_feed()
    {
        var booking = await Booked();
        Activity.Add(Debit("1", booking));
        await Run();
        Activity.Add(Debit("2", booking));

        await AssertStops("itemBookingTwice", "2", entries: 1);
    }

    [Test]
    public async Task A_booking_reference_that_is_twice_in_a_page_stops_the_feed()
    {
        var booking = await Booked();
        Activity.Add(Debit("1", booking)).Add(Debit("2", booking));

        await AssertStops("itemBookingTwice", "2", entries: 0);
    }

    [Test]
    public async Task An_item_that_is_put_right_is_taken_in_and_the_feed_starts_again()
    {
        Activity.Credit("1", 1000m).Add(Debit("2", Nobodys));
        await AssertStops("itemBookingUnknown", "2", entries: 0);

        Activity.Replace(1, Debit("2", booking: null));
        Assert.That(await Run(), Is.EqualTo(RunEnd.Done));

        Assert.That(await Entries(_channels, _feedId), Has.Count.EqualTo(2));
        var feed = await FeedById(_channels, _feedId);
        Assert.That((feed.StopReason, feed.StoppedSince, feed.ServingLimit), Is.EqualTo(((string?)null, (DateTimeOffset?)null, 2L)));
    }

    // ---- CH5 R29 to R31: money that arrives, and a payment that comes back ----

    [TestCase("INV 20417")]
    [TestCase(null)]
    public async Task The_credit_of_an_inward_payment_gets_its_payer_and_no_end_to_end_id(string? reference)
    {
        var booking = await _payments.Inward(_account, reference);
        Activity.Add(Credit("1", booking, 250m));

        Assert.That(await Run(), Is.EqualTo(RunEnd.Done));

        var entry = (await Entries(_channels, _feedId)).Single();
        Assert.That(Details(entry), Is.EqualTo((booking.Text, (string?)null, "Aroha Ngāta", "12-3456-0123456-000", reference)));
        Assert.That((entry.MadeFrom, entry.Direction, entry.ReturnOf, entry.ReturnReason), Is.EqualTo(("movement", "credit", (string?)null, (string?)null)));
    }

    [TestCase(1)]
    [TestCase(100)]
    public async Task The_credit_that_sends_a_payment_back_returns_the_entry_of_its_debit_and_says_why(int pageSize)
    {
        var debit = await Booked();
        var credit = await _payments.ComesBack(debit);
        Activity.PageSize = pageSize;
        Activity.Credit("1", 1000m).Add(Debit("2", debit)).Add(Credit("3", credit));

        Assert.That(await Run(), Is.EqualTo(RunEnd.Done));

        var entries = await Entries(_channels, _feedId);
        Assert.That(entries, Has.Count.EqualTo(3));
        Assert.That((entries[2].MadeFrom, entries[2].Direction, entries[2].ReturnOf, entries[2].ReturnReason), Is.EqualTo(("movement", "credit", entries[1].EntryId, "AC04")));
        Assert.That(Details(entries[2]), Is.EqualTo((credit.Text, "pay-1", "Harbour Supplies Ltd", "06-0501-0987654-001", "Order 88")));
        Assert.That(entries[2].StatementBalance, Is.EqualTo(entries[0].StatementBalance));
        Assert.That((entries[1].ReturnOf, entries[1].ReturnReason), Is.EqualTo(((string?)null, (string?)null)));

        Activity.Add(Activity.Items[2]);
        Activity.Balance = Money.Of(1000m, Currency.FromCode("NZD"));
        Assert.That(await Run(), Is.EqualTo(RunEnd.Done), "the same activity again");
        Assert.That(await Entries(_channels, _feedId), Has.Count.EqualTo(3));
    }

    [Test]
    public async Task A_credit_that_returns_a_booking_which_no_entry_of_the_feed_has_stops_the_feed()
    {
        var credit = await _payments.ComesBack(await Booked());
        Activity.Credit("1", 1000m).Add(Credit("2", credit));

        await AssertStops("itemReturnsUnknown", "2", entries: 0);
    }

    [TestCase(Direction.Credit, 600.01)]
    [TestCase(Direction.Debit, 600)]
    public async Task The_credit_that_sends_a_payment_back_still_has_to_fit_its_booking(Direction direction, decimal amount)
    {
        var debit = await Booked();
        var credit = await _payments.ComesBack(debit);
        Activity.Add(Debit("1", debit)).Add(Activity.MovementOf("2", direction, amount, booking: credit));

        await AssertStops("itemBookingDiffers", "2", entries: 0);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task A_debit_that_came_back_can_still_be_undone_once(bool inOnePage)
    {
        var debit = await Booked();
        Activity.Add(Debit("1", debit)).Add(Credit("2", await _payments.ComesBack(debit)));
        if (!inOnePage)
        {
            await Run();
        }

        Activity.Undo("3", undoes: "1");
        Assert.That(await Run(), Is.EqualTo(RunEnd.Done));

        var entries = await Entries(_channels, _feedId);
        Assert.That((entries[2].MadeFrom, entries[2].Direction, entries[2].ReturnOf, entries[2].ReturnReason), Is.EqualTo(("undoing", "credit", entries[0].EntryId, (string?)null)));

        Activity.Undo("4", undoes: "1");
        await AssertStops("itemUndoneTwice", "4", entries: 3);
    }

    [Test]
    public async Task The_credit_that_sent_a_payment_back_can_be_undone()
    {
        var debit = await Booked();
        Activity.Add(Debit("1", debit)).Add(Credit("2", await _payments.ComesBack(debit)));
        await Run();
        Activity.Undo("3", undoes: "2");

        Assert.That(await Run(), Is.EqualTo(RunEnd.Done));

        var entries = await Entries(_channels, _feedId);
        Assert.That((entries[2].MadeFrom, entries[2].Direction, entries[2].ReturnOf, entries[2].ReturnReason), Is.EqualTo(("undoing", "debit", entries[1].EntryId, (string?)null)));
    }

    // ---- CH6 R33: an inward payment that goes back ----

    [TestCase(true, "INV 20417", 1)]
    [TestCase(true, "INV 20417", 100)]
    [TestCase(true, null, 100)]
    [TestCase(false, "INV 20417", 1)]
    [TestCase(false, "INV 20417", 100)]
    [TestCase(false, null, 100)]
    public async Task The_debit_that_sends_an_inward_payment_back_returns_the_entry_of_its_credit_and_says_why(bool byTheCustomer, string? reference, int pageSize)
    {
        var credit = await _payments.Inward(_account, reference);
        var debit = await GoesBack(byTheCustomer, credit);
        Activity.PageSize = pageSize;
        Activity.Credit("1", 1000m).Add(Credit("2", credit, 250m)).Add(Debit("3", debit, 250m));

        Assert.That(await Run(), Is.EqualTo(RunEnd.Done));

        var entries = await Entries(_channels, _feedId);
        Assert.That(entries, Has.Count.EqualTo(3));
        Assert.That(
            (entries[2].MadeFrom, entries[2].Direction, entries[2].Kind, entries[2].ReturnOf, entries[2].ReturnReason),
            Is.EqualTo(("movement", "debit", "ordinary", entries[1].EntryId, byTheCustomer ? "MS02" : "FOCR")));
        Assert.That(Details(entries[2]), Is.EqualTo((debit.Text, byTheCustomer ? "ret-1" : null, "Aroha Ngāta", "12-3456-0123456-000", reference)));
        Assert.That(entries[2].StatementBalance, Is.EqualTo(entries[0].StatementBalance));
        Assert.That((entries[1].ReturnOf, entries[1].ReturnReason), Is.EqualTo(((string?)null, (string?)null)));

        Activity.Add(Activity.Items[2]);
        Activity.Balance = Money.Of(1000m, Currency.FromCode("NZD"));
        Assert.That(await Run(), Is.EqualTo(RunEnd.Done), "the same activity again");
        Assert.That(await Entries(_channels, _feedId), Has.Count.EqualTo(3));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task A_debit_that_returns_a_credit_which_no_entry_of_the_feed_has_stops_the_feed(bool byTheCustomer)
    {
        var debit = await GoesBack(byTheCustomer, await _payments.Inward(_account));
        Activity.Credit("1", 1000m).Add(Debit("2", debit, 250m));

        await AssertStops("itemReturnsUnknown", "2", entries: 0);
    }

    [TestCase(Direction.Debit, 250.01)]
    [TestCase(Direction.Credit, 250)]
    public async Task The_debit_that_sends_an_inward_payment_back_still_has_to_fit_its_booking(Direction direction, decimal amount)
    {
        var credit = await _payments.Inward(_account);
        var debit = await GoesBack(byTheCustomer: true, credit);
        Activity.Add(Credit("1", credit, 250m)).Add(Activity.MovementOf("2", direction, amount, booking: debit));

        await AssertStops("itemBookingDiffers", "2", entries: 0);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task The_debit_that_sent_an_inward_payment_back_can_be_undone_and_so_can_its_credit(bool byTheCustomer)
    {
        var credit = await _payments.Inward(_account);
        Activity.Add(Credit("1", credit, 250m)).Add(Debit("2", await GoesBack(byTheCustomer, credit), 250m)).Undo("3", undoes: "2").Undo("4", undoes: "1");

        Assert.That(await Run(), Is.EqualTo(RunEnd.Done));

        var entries = await Entries(_channels, _feedId);
        Assert.That(entries.Skip(2).Select(entry => (entry.MadeFrom, entry.Direction, entry.ReturnOf, entry.ReturnReason)), Is.EqualTo(new[]
        {
            ("undoing", "credit", entries[1].EntryId, (string?)null), ("undoing", "debit", entries[0].EntryId, (string?)null),
        }));
        Assert.That(entries.Skip(2).Select(Details), Is.All.EqualTo(((string?)null, (string?)null, (string?)null, (string?)null, (string?)null)));
    }

    /// <summary>The debit that sends the inward payment of a credit back: that of a return instruction, or that of a recall.</summary>
    private Task<BookingReference> GoesBack(bool byTheCustomer, BookingReference credit) =>
        byTheCustomer ? _payments.SentBack(_account, credit) : _payments.Recalled(credit);

    private CannedAccount Activity => _backend.Account(_account);

    private Movement Credit(string id, BookingReference booking, decimal amount = 600m) => Activity.MovementOf(id, Direction.Credit, amount, booking: booking);

    private Movement Debit(string id, BookingReference? booking, decimal amount = 600m) => Activity.MovementOf(id, Direction.Debit, amount, booking: booking);

    private Task<RunEnd> Run() =>
        new IntakeRun(Contexts(_channels), _backend, _bookings, new FakeTimeProvider(Now), _log, Alerts.Quiet()).Run(_feedId, businessDate: null, CancellationToken.None);

    /// <summary>A run, or null when it threw.</summary>
    private async Task<RunEnd?> RunThatMayThrow()
    {
        try
        {
            return await Run();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The reference of the booking of a new instruction, on the feed's account unless the test says another.</summary>
    private Task<BookingReference> Booked(string instructionId = "pay-1", string? reference = "Order 88", string? account = null) =>
        _payments.Booked(account ?? _account, instructionId, reference);

    /// <summary>A run stops the feed at the item, for the reason. Nothing of its page is taken in, and the position does not move.</summary>
    private async Task AssertStops(string reason, string item, int entries)
    {
        var before = await FeedById(_channels, _feedId);

        Assert.That(await Run(), Is.EqualTo(RunEnd.Stopped));

        var feed = await FeedById(_channels, _feedId);
        Assert.That((feed.StopReason, feed.StopItemBackend, feed.StopItemId, feed.StoppedSince), Is.EqualTo((reason, "canned", item, (DateTimeOffset?)Now)));
        Assert.That(feed.IntakePosition, Is.EqualTo(before.IntakePosition));
        Assert.That(await Entries(_channels, _feedId), Has.Count.EqualTo(entries));
    }

    private static (string?, string?, string?, string?, string?) Details(StatementEntryRecord entry) =>
        (entry.BookingReference, entry.EndToEndId, entry.CounterpartyName, entry.CounterpartyAccount, entry.Reference);
}
