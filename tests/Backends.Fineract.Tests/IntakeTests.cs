using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Backends.Fineract.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Intake;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Payments;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Payments.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>CH9 R25: intake of Channels against the adapter, with the stand-in as its Fineract and a test database.</summary>
public sealed class IntakeTests : AdapterFixture
{
    [Test]
    public async Task A_run_takes_the_whole_history_in_and_a_second_run_appends_nothing_and_checks_again()
    {
        var (channels, bank, feedId) = await OpenBankWithFeed();
        var salary = bank.Account.Deposit(100.10m);
        var mistake = bank.Account.Deposit(50m);
        bank.Account.Withdraw(30.05m);
        bank.Account.Hold(5m);
        bank.Account.Undo(mistake);
        bank.Account.Deposit(10m, new DateOnly(2026, 11, 5));

        Assert.That(await Run(channels, bank, feedId), Is.EqualTo(RunEnd.Done));

        var entries = await Entries(channels, feedId);
        Assert.That(entries.Select(entry => (entry.SourceBackend, entry.SourceId, entry.Direction, entry.Amount)), Is.EqualTo(new[]
        {
            ("fineract", "S1", "credit", Nzd(100.10m)),
            ("fineract", "S2", "credit", Nzd(50m)),
            ("fineract", "S3", "debit", Nzd(30.05m)),
            ("fineract", "J4", "debit", Nzd(50m)),
            ("fineract", "S5", "credit", Nzd(10m)),
        }));
        Assert.That((salary, mistake), Is.EqualTo((1L, 2L)));
        Assert.That(entries.Select(entry => entry.ReturnOf), Is.EqualTo(new[] { null, null, null, entries[1].EntryId, null }));
        Assert.That((entries[4].BookingDate, entries[4].ValueDate), Is.EqualTo((BusinessDate.Of(2026, 12, 6), BusinessDate.Of(2026, 11, 5))));
        await AssertAgrees(channels, bank, feedId, count: 5, checks: 1);

        Assert.That(await Run(channels, bank, feedId), Is.EqualTo(RunEnd.Done));

        Assert.That((await Entries(channels, feedId)).Select(entry => entry.EntryId), Is.EqualTo(entries.Select(entry => entry.EntryId)));
        await AssertAgrees(channels, bank, feedId, count: 5, checks: 2);
    }

    [Test]
    public async Task A_run_that_was_stopped_after_a_page_is_brought_to_the_same_entries_by_the_next()
    {
        var (channels, stopped, stoppedFeed) = await OpenBankWithFeed();
        var (_, quiet, quietFeed) = await OpenBankWithFeed();
        foreach (var account in new[] { stopped.Account, quiet.Account })
        {
            for (var n = 1; n <= 449; n++)
            {
                account.Deposit(n);
            }

            account.Undo(3);
        }

        stopped.StandIn.Before(Bank.IsJournal, stopped.StandIn.GoAway, nth: 2);
        Assert.That(await Run(channels, stopped, stoppedFeed), Is.EqualTo(RunEnd.Unreachable));
        Assert.That(await Entries(channels, stoppedFeed), Has.Count.EqualTo(200));
        var behind = await FeedById(channels, stoppedFeed);
        Assert.That((behind.IntakePosition, behind.ServingLimit, behind.StopReason), Is.EqualTo(("1:200:200", 0L, (string?)null)));

        stopped.StandIn.ComeBack();
        Assert.That(await Run(channels, stopped, stoppedFeed), Is.EqualTo(RunEnd.Done));
        Assert.That(await Run(channels, quiet, quietFeed), Is.EqualTo(RunEnd.Done));

        Assert.That((await Entries(channels, stoppedFeed)).Select(What), Is.EqualTo((await Entries(channels, quietFeed)).Select(What)));
        await AssertAgrees(channels, stopped, stoppedFeed, count: 450, checks: 1);
        await AssertAgrees(channels, quiet, quietFeed, count: 450, checks: 1);
    }

    [Test]
    public async Task An_entry_that_shows_late_is_appended_last_and_no_entry_comes_twice()
    {
        var (channels, bank, feedId) = await OpenBankWithFeed();
        bank.Account.Deposit(1m);
        var late = bank.Account.Deposit(2m, heldBack: true);
        bank.Account.Deposit(3m);
        Assert.That(await Run(channels, bank, feedId), Is.EqualTo(RunEnd.Done));
        bank.Account.LetGo(late);

        Assert.That(await Run(channels, bank, feedId), Is.EqualTo(RunEnd.Done));

        Assert.That((await Entries(channels, feedId)).Select(entry => entry.SourceId), Is.EqualTo(new[] { "S1", "S3", "S2" }));
        Assert.That((await FeedById(channels, feedId)).IntakePosition, Is.EqualTo("1:3:3"));
        Assert.That(Warnings, Has.Count.EqualTo(1));
        await AssertAgrees(channels, bank, feedId, count: 3, checks: 2);
    }

    /// <summary>CH4 R40 and R43: an instruction that the payments module has booked through the adapter comes back as an entry.</summary>
    [Test]
    public async Task The_debit_of_an_instruction_is_appended_with_what_the_payments_module_knows_of_it()
    {
        var (channels, bank, feedId) = await OpenBankWithFeed();
        bank.Account.Deposit(1000m);
        var payments = PaymentsStore.Contexts((await TestRun.SharedDatabase()).Payments);
        using var meter = new AnsweredMeter();
        var instruction = new PaymentInstruction(
            CustomerId(), "pay-1", AccountNumber.Of((await FeedById(channels, feedId)).AccountNumber), Nzd(600m), new Payee("Harbour Supplies Ltd", "06-0501-0987654-001"), "Order 88");
        var taking = new InstructionTaking(
            payments, new Answering(payments, bank.Backend, Time, meter.Factory, NullLogger<Answering>.Instance), new GateOfTest(), Time, NullLogger<InstructionTaking>.Instance);
        Assert.That(await taking.Take(instruction, CancellationToken.None), Is.InstanceOf<TakingOutcome.Answered>().With.Property("Answer").EqualTo(new PaymentAnswer.Accepted()));

        Assert.That(await Run(channels, bank, feedId, new KnownBookings(payments)), Is.EqualTo(RunEnd.Done));

        var entries = await Entries(channels, feedId);
        Assert.That(
            entries.Select(entry => (entry.Direction, entry.Amount, entry.EndToEndId, entry.CounterpartyName, entry.CounterpartyAccount, entry.Reference)),
            Is.EqualTo(new (string, Money, string?, string?, string?, string?)[]
            {
                ("credit", Nzd(1000m), null, null, null, null), ("debit", Nzd(600m), "pay-1", "Harbour Supplies Ltd", "06-0501-0987654-001", "Order 88"),
            }));
        await AssertAgrees(channels, bank, feedId, count: 2, checks: 1);
    }

    private static (long, string, string, Money, Money, BusinessDate, BusinessDate, string, string, bool) What(StatementEntryRecord entry) => (
        entry.SequenceNumber, entry.MadeFrom, entry.Direction, entry.Amount, entry.StatementBalance, entry.BookingDate, entry.ValueDate, entry.Kind, entry.SourceId, entry.ReturnOf is not null);

    /// <summary>A stand-in whose account has a feed in the run's shared test database.</summary>
    private async Task<(string Channels, Bank Bank, int FeedId)> OpenBankWithFeed()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        return (database.Channels, await OpenBank(account), feedId);
    }

    private Task<RunEnd> Run(string channels, Bank bank, int feedId, IKnownBookings? bookings = null) =>
        new IntakeRun(Contexts(channels), bank.Backend, bookings ?? new NoBookings(), Time, NullLogger<IntakeRun>.Instance, Alerts.Quiet()).Run(feedId, businessDate: null, CancellationToken.None);

    /// <summary>The feed has so many entries, all served, its check agreed with the stand-in's balance, and CH2's invariants hold.</summary>
    private static async Task AssertAgrees(string channels, Bank bank, int feedId, int count, int checks)
    {
        await Invariants.Hold(channels, feedId);
        var feed = await FeedById(channels, feedId);
        Assert.That((feed.LastSequenceNumber, feed.ServingLimit, feed.StopReason), Is.EqualTo(((long)count, (long)count, (string?)null)));
        Assert.That(feed.LastStatementBalance, Is.EqualTo(Nzd(bank.Account.Balance)));
        var made = await Checks(channels, feedId);
        Assert.That(made, Has.Count.EqualTo(checks));
        Assert.That(made.Select(check => check.StatementBalance), Is.EqualTo(made.Select(check => check.BackendBalance)));
    }

    private static Money Nzd(decimal amount) => Money.Of(amount, Currency.FromCode("NZD"));
}
