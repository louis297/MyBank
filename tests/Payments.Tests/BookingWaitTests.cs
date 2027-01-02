using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Payments.Tests.Support;

namespace MyBank.Payments.Tests;

/// <summary>CH10 R16: what a backend last said of a booking that it has not made, each test on a fresh database.</summary>
public sealed class BookingWaitTests : GoingBackFixture
{
    private const string Said = "GET /savingsaccounts/external-id/99-0001-0000002-000: no answer within 30 seconds";

    private static readonly BookingAnswer NoAnswer = new BookingAnswer.TryAgainLater(Said);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override bool OnAFreshDatabase => true;

    [Test]
    public async Task For_an_instruction_the_row_is_written_by_the_request_and_anew_by_each_tick_of_completion()
    {
        Backend.Answer = NoAnswer;

        Assert.That(await Take(Instruction()), Is.EqualTo(Later));
        await AssertTheOneRow(times: 1, Now);

        await TwoTicksOfCompletion();
        await AssertTheOneRow(times: 3, Now + Interval + Interval);
    }

    [Test]
    public async Task For_a_return_instruction_it_is_that_of_its_debit()
    {
        var inward = await Arrives();
        Backend.Answer = NoAnswer;

        Assert.That(await SendBack(ReturnFor(inward), inward), Is.EqualTo(Later));

        await AssertTheOneRow(times: 1, Now);
    }

    [Test]
    public async Task For_a_recall_the_row_is_written_by_the_request_and_anew_by_each_tick_of_completion()
    {
        var inward = await Arrives();
        Backend.Answer = NoAnswer;

        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(new RecallOutcome.TryAgainLater()));
        await AssertTheOneRow(times: 1, Now);

        await TwoTicksOfCompletion();
        await AssertTheOneRow(times: 3, Now + Interval + Interval);
    }

    [Test]
    public async Task For_a_credit_of_clearing_the_row_is_written_by_each_tick()
    {
        await Injected();
        await AskForWindow();
        Backend.Answer = NoAnswer;

        await OneTick().Run(CancellationToken.None);
        await AssertTheOneRow(times: 1, Now);

        Time.Advance(TimeSpan.FromSeconds(10));
        await OneTick().Run(CancellationToken.None);
        await AssertTheOneRow(times: 2, Now.AddSeconds(10));
    }

    [Test]
    public async Task The_last_text_is_kept_and_cut_to_400_code_points()
    {
        var instruction = Instruction();
        Backend.Answer = NoAnswer;
        await Take(instruction);
        Backend.Answer = new BookingAnswer.TryAgainLater(new string('x', 500));
        await Take(instruction);
        Assert.That((await Rows()).Select(row => row.LastReason), Is.EqualTo(new[] { new string('x', 400) }));

        // The 400th code point is a pair of surrogates, and is kept whole.
        Backend.Answer = new BookingAnswer.TryAgainLater(new string('x', 399) + "\U0001F3E6" + "yz");
        await Take(instruction);
        Assert.That((await Rows()).Select(row => (row.LastReason, row.Times)), Is.EqualTo(new[] { (new string('x', 399) + "\U0001F3E6", 3) }));
    }

    [Test]
    public async Task Once_the_backend_has_booked_or_refused_the_row_is_as_it_was_and_with_no_such_answer_there_is_none()
    {
        await Take(Instruction());
        Backend.Answer = Refused;
        await Take(Instruction());
        Assert.That(await Rows(), Is.Empty);

        var instruction = Instruction();
        Backend.Answer = NoAnswer;
        await Take(instruction);
        Backend.Answer = Booked;
        Time.Advance(Interval);
        Assert.That(await Take(instruction), Is.InstanceOf<TakingOutcome.Answered>());

        await AssertTheOneRow(times: 1, Now);
    }

    [Test]
    public async Task A_row_that_cannot_be_written_is_a_warning_and_changes_nothing_else()
    {
        Backend.Answer = NoAnswer;
        await using var other = new SqlConnection(Store);
        await other.OpenAsync();
        await using var transaction = (SqlTransaction)await other.BeginTransactionAsync();
        await using var hold = new SqlCommand("SELECT COUNT(*) FROM payments.BookingWait WITH (TABLOCKX, HOLDLOCK)", other, transaction);
        await hold.ExecuteScalarAsync();
        var contexts = PaymentsStore.Contexts(Store, lockTimeout: TimeSpan.FromMilliseconds(100));
        var taking = new InstructionTaking(
            contexts, new Answering(contexts, Backend, Time, Meter.Factory, Logger<Answering>()), Gate, Time, Logger<InstructionTaking>());

        Assert.That(await taking.Take(Instruction(), CancellationToken.None), Is.EqualTo(Later));

        await transaction.RollbackAsync();
        var kept = await TheOne();
        Assert.That((kept.States.Single().State, (await Rows()).Count), Is.EqualTo(("received", 0)));
        Assert.That(
            Log.Entries.Where(entry => entry.Level == LogLevel.Warning).Select(entry => entry.Message),
            Has.One.Contains("What the backend last said").And.Contains(kept.Bookings.Single().BookingReference));
    }

    private async Task TwoTicksOfCompletion()
    {
        Time.Advance(Interval);
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);
        Time.Advance(Interval);
        await host.WaitForTicks(2);
    }

    /// <summary>The store has one row: for the booking that was asked for last, with the text of <see cref="NoAnswer"/>.</summary>
    private async Task AssertTheOneRow(int times, DateTimeOffset lastAt) => Assert.That(
        (await Rows()).Select(row => (row.BookingReference, row.Times, row.LastAt, row.LastReason)),
        Is.EqualTo(new[] { (Backend.Asked[^1].Reference.Text, times, lastAt, Said) }));

    private async Task<List<BookingWaitRecord>> Rows()
    {
        await using var context = Contexts.Create();
        return await context.BookingWaits.AsNoTracking().ToListAsync();
    }
}
