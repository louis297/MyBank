using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;
using MyBank.Payments.Waiting;
using MyBank.Primitives;

namespace MyBank.Payments.Tests;

/// <summary>CH10 R17 and R20 to R22: what an operator reads of the payments module, each test on a fresh database.</summary>
public sealed class OperatorReadTests : GoingBackFixture
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    private static readonly BookingAnswer Closed = new BookingAnswer.Refused(RefusalReason.AccountClosed);

    protected override bool OnAFreshDatabase => true;

    // ---- R20: the waiting work ----

    [Test]
    public async Task With_nothing_that_waits_there_are_three_zeros_and_an_empty_list()
    {
        await Take(Instruction());
        await Injected();

        AssertWaiting(await Waiting(), instructions: 0, recalls: 0, clearingBookings: 0);
    }

    [Test]
    public async Task The_waiting_work_is_each_kind_with_its_fields_the_longest_first()
    {
        var comesBack = await SentPayment(Instruction());
        await Return(NewRequest(), comesBack.PaymentId);
        var (sentBack, recalled) = (await Arrives(), await Arrives());
        Backend.Answer = new BookingAnswer.TryAgainLater("no answer within 30 seconds");

        var first = await WindowOfOneTick();
        Time.Advance(Minute);
        var payment = Instruction();
        await Take(payment);
        Time.Advance(Minute);
        var returned = ReturnFor(sentBack);
        await SendBack(returned, sentBack);
        Time.Advance(Minute);
        await Recall(NewRequest(), recalled.Id);
        Time.Advance(Minute);
        var inward = await Injected();
        var second = await WindowOfOneTick();
        await Injected();

        var (once, again) = (new Func<int, Asked>(minutes => new Asked(1, Now + (minutes * Minute), "no answer within 30 seconds")), new Asked(2, Now + (4 * Minute), "no answer within 30 seconds"));
        AssertWaiting(
            await Waiting(),
            instructions: 2,
            recalls: 1,
            clearingBookings: 2,
            new WaitingItem.ClearingBooking(IsReturn: true, comesBack.PaymentId, first, comesBack.Account, Nzd(600m), Now, again),
            new WaitingItem.Instruction(await PaymentIdOf(payment), Customer, payment.InstructionId, IsReturn: false, payment.Account.Text, Nzd(600m), Now + Minute, once(1)),
            new WaitingItem.Instruction(await PaymentIdOf(returned), Customer, returned.InstructionId, IsReturn: true, sentBack.Payment.Account.Text, Nzd(250m), Now + (2 * Minute), once(2)),
            new WaitingItem.Recall(recalled.Id, recalled.Payment.Account.Text, Nzd(250m), Now + (3 * Minute), once(3)),
            new WaitingItem.ClearingBooking(IsReturn: false, inward.Id, second, inward.Payment.Account.Text, Nzd(250m), Now + (4 * Minute), once(4)));
    }

    [Test]
    public async Task What_the_backend_has_said_nothing_of_is_there_with_nothing_said()
    {
        using var stop = new CancellationTokenSource();
        Backend.Before = (_, _) => stop.CancelAsync();
        var instruction = Instruction();
        Assert.That(async () => await Taking().Take(instruction, stop.Token), Throws.InstanceOf<OperationCanceledException>());

        AssertWaiting(
            await Waiting(),
            instructions: 1,
            recalls: 0,
            clearingBookings: 0,
            new WaitingItem.Instruction(await PaymentIdOf(instruction), Customer, instruction.InstructionId, IsReturn: false, instruction.Account.Text, Nzd(600m), Now, Asked: null));
    }

    [Test]
    public async Task Of_120_that_wait_all_are_counted_and_the_100_that_have_waited_longest_are_given()
    {
        Backend.Answer = OutOfReach;
        var ids = new List<string>();
        for (var i = 0; i < 120; i++)
        {
            var instruction = Instruction();
            await Take(instruction);
            ids.Add(instruction.InstructionId);
            Time.Advance(TimeSpan.FromSeconds(1));
        }

        var work = await Waiting();

        Assert.That(work.Instructions, Is.EqualTo(120));
        Assert.That(work.Longest.Cast<WaitingItem.Instruction>().Select(item => item.InstructionId), Is.EqualTo(ids.Take(100)));
    }

    // ---- R21: the refused credits ----

    [Test]
    public async Task With_no_refused_credit_there_are_two_zeros_and_two_empty_lists()
    {
        await SentPayment(Instruction());
        await Injected();

        var refused = await RefusedOnes();

        Assert.That((refused.InwardPayments, refused.Returns), Is.EqualTo((0, 0)));
        Assert.That(refused.HeldForCustomers, Is.Empty);
        Assert.That(refused.Last, Is.Empty);
    }

    [Test]
    public async Task The_refused_credits_are_counted_by_their_kind_summed_for_the_customers_and_given_the_last_first()
    {
        var (first, second, third) = (
            await SentPayment(Instruction()), await SentPayment(Instruction() with { Amount = Money(100.25m, "USD") }), await SentPayment(Instruction() with { Amount = Nzd(300.50m) }));
        var given = new List<RefusedCredit>();
        foreach (var (payment, amount) in new[] { (first, Nzd(600m)), (second, Money(100.25m, "USD")), (third, Nzd(300.50m)) })
        {
            await Return(NewRequest(), payment.PaymentId);
            Backend.Answer = Closed;
            Time.Advance(Minute);
            given.Insert(0, new RefusedCredit(IsReturn: true, payment.PaymentId, payment.Account, amount, "accountClosed", Time.GetUtcNow(), await WindowOfOneTick()));
        }

        Time.Advance(Minute);
        var inward = await Injected();
        Backend.Answer = new BookingAnswer.Refused(RefusalReason.CurrencyDiffers);
        given.Insert(0, new RefusedCredit(IsReturn: false, inward.Id, inward.Payment.Account.Text, Nzd(250m), "currencyDiffers", Time.GetUtcNow(), await WindowOfOneTick()));

        var refused = await RefusedOnes();

        Assert.That((refused.InwardPayments, refused.Returns), Is.EqualTo((1, 3)));
        Assert.That(refused.HeldForCustomers, Is.EqualTo(new[] { Nzd(900.50m), Money(100.25m, "USD") }));
        Assert.That(refused.Last, Is.EqualTo(given));
    }

    [Test]
    public async Task An_amount_is_read_in_the_decimals_of_its_currency()
    {
        await Injected(Inward() with { Amount = Money(1050m, "JPY") });
        await Injected(Inward() with { Amount = Money(1.234m, "KWD") });
        Backend.Answer = Closed;
        await WindowOfOneTick();

        Assert.That((await RefusedOnes()).Last.Select(credit => credit.Amount.ToLogText()), Is.EquivalentTo(new[] { "1050 JPY", "1.234 KWD" }));
    }

    [Test]
    public async Task Of_102_that_were_refused_all_are_counted_and_the_100_that_were_refused_last_are_given()
    {
        for (var i = 0; i < 102; i++)
        {
            await Inject(NewRequest(), Inward());
        }

        Backend.Answer = Closed;
        await WindowOfOneTick();
        Time.Advance(Minute);
        await OneTick().Run(CancellationToken.None);

        var refused = await RefusedOnes();

        Assert.That((refused.InwardPayments, refused.Last.Count), Is.EqualTo((102, 100)));
        Assert.That(refused.Last.Select(credit => credit.RefusedAt), Is.EqualTo(Enumerable.Repeat(Now + Minute, 2).Concat(Enumerable.Repeat(Now, 98))));
    }

    // ---- R22: one inward payment ----

    [Test]
    public async Task An_id_that_no_inward_payment_has_is_unknown() =>
        Assert.That(await Payment("7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a"), Is.Null);

    [Test]
    public async Task The_credit_of_an_inward_payment_is_read_in_each_of_its_states()
    {
        var (booked, refused) = (await Injected(), await Injected());
        await AssertCredit(booked, new InwardCredit("waiting", WindowNumber: null, Now, Reason: null));

        Time.Advance(Minute);
        Backend.Answer = OutOfReach;
        var number = await WindowOfOneTick();
        await AssertCredit(booked, new InwardCredit("settling", number, Now + Minute, Reason: null));

        Time.Advance(Minute);
        Backend.AnswerTo = asked => asked.Account == refused.Payment.Account ? Closed : Booked;
        await OneTick().Run(CancellationToken.None);
        await AssertCredit(booked, new InwardCredit("booked", number, Now + (2 * Minute), Reason: null));
        await AssertCredit(refused, new InwardCredit("refused", number, Now + (2 * Minute), "accountClosed"));
    }

    [Test]
    public async Task Each_debit_that_would_send_it_back_is_there_the_oldest_first_with_what_asked_for_it()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        Backend.Answer = Refused;
        Time.Advance(Minute);
        await SendBack(instruction, inward);
        Backend.Answer = OutOfReach;
        Time.Advance(Minute);
        await Recall(NewRequest(), inward.Id);
        var byTheInstruction = new InwardReturnDebit(await PaymentIdOf(instruction), RecalledBy: null, RecalledAt: null, "refused", Now + Minute, "insufficientFunds");
        var recalledAt = Now + (2 * Minute);
        Assert.That(
            (await Payment(inward.Id))?.ReturnDebits, Is.EqualTo(new[] { byTheInstruction, new InwardReturnDebit(PaymentId: null, Operator, recalledAt, "asking", recalledAt, Reason: null) }));

        // The answer comes later than the recall. And a row that CH6 wrote has no reason: it means the only one that there was.
        Backend.Answer = Booked;
        Time.Advance(Minute);
        await Recalling(Backend).Finish(inward.Id, Answerer.Completion, CancellationToken.None);
        await using (var context = Contexts.Create())
        {
            await context.ReturnDebits.Where(row => row.State == "refused").ExecuteUpdateAsync(set => set.SetProperty(row => row.RefusalReason, (string?)null));
        }

        Assert.That(
            (await Payment(inward.Id))?.ReturnDebits, Is.EqualTo(new[] { byTheInstruction, new InwardReturnDebit(PaymentId: null, Operator, recalledAt, "booked", Now + (3 * Minute), Reason: null) }));
    }

    private async Task AssertCredit(Arrived inward, InwardCredit credit)
    {
        var report = await Payment(inward.Id);
        Assert.That(report, Is.Not.Null);
        Assert.That(
            (report!.InwardPaymentId, report.AccountNumber, report.Amount, report.InjectedBy, report.InjectedAt),
            Is.EqualTo((inward.Id, inward.Payment.Account.Text, Nzd(250m), Operator, Now)));
        Assert.That(report.Credit, Is.EqualTo(credit));
        Assert.That(report.ReturnDebits, Is.Empty);
    }

    private static void AssertWaiting(WaitingWork work, int instructions, int recalls, int clearingBookings, params WaitingItem[] longest)
    {
        Assert.That((work.Instructions, work.Recalls, work.ClearingBookings), Is.EqualTo((instructions, recalls, clearingBookings)));
        Assert.That(work.Longest, Is.EqualTo(longest));
    }

    private Task<WaitingWork> Waiting() => new WaitingWorkReading(Contexts).Read(CancellationToken.None);

    private Task<RefusedCredits> RefusedOnes() => new RefusedCreditReading(Contexts).Read(CancellationToken.None);

    private Task<InwardPaymentReport?> Payment(string inwardPaymentId) => new InwardPaymentReading(Contexts).Read(inwardPaymentId, CancellationToken.None);

    private static Money Money(decimal amount, string currency) => Primitives.Money.Of(amount, Currency.FromCode(currency));

    /// <summary>Asks for a window, and lets one tick carry it out. Gives back its number.</summary>
    private async Task<int> WindowOfOneTick()
    {
        var number = await AskForWindow();
        await OneTick().Run(CancellationToken.None);
        return number;
    }

    /// <summary>A payment instruction that the backend booked and a window has sent.</summary>
    private async Task<(string PaymentId, string Account)> SentPayment(PaymentInstruction instruction)
    {
        Backend.Answer = Booked;
        await Take(instruction);
        await WindowOfOneTick();
        return (await PaymentIdOf(instruction), instruction.Account.Text);
    }
}
