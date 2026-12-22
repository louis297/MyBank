using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Payments.Tests;

/// <summary>CH6 R29: what the payments module knows of a debit that sends an inward payment back.</summary>
public sealed class KnownReturnDebitsTests : GoingBackFixture
{
    /// <summary>What is said of a booking, as texts, so that a wrong part is shown.</summary>
    private sealed record Said(
        string Account, Direction Direction, Money? Amount, string? EndToEndId, string? Name, string? CounterpartyAccount, string? Reference, string? Returns, string? Reason);

    [TestCase("asking", "INV 20417")]
    [TestCase("booked", "INV 20417")]
    [TestCase("refused", "INV 20417")]
    [TestCase("booked", null)]
    public async Task Of_the_debit_of_a_return_instruction_it_knows_the_instruction_the_payer_and_the_credit(string state, string? reference)
    {
        var inward = await Arrives(Inward() with { Reference = reference });
        var instruction = ReturnFor(inward);
        Backend.Answer = AnswerFor(state);
        await SendBack(instruction, inward);
        var debit = (await InStore(inward)).ReturnDebits.Single();
        Assert.That(debit.State, Is.EqualTo(state));

        Assert.That(await Known(debit.BookingReference), Is.EqualTo(new[] { Expected(inward, instruction.InstructionId, reference, "MS02") }));
    }

    [TestCase("asking", "INV 20417")]
    [TestCase("booked", "INV 20417")]
    [TestCase("refused", "INV 20417")]
    [TestCase("booked", null)]
    public async Task Of_the_debit_of_a_recall_it_knows_the_payer_and_the_credit_and_no_end_to_end_id(string state, string? reference)
    {
        var inward = await Arrives(Inward() with { Reference = reference });
        Backend.Answer = AnswerFor(state);
        await Recall(NewRequest(), inward.Id);
        var debit = (await InStore(inward)).ReturnDebits.Single();
        Assert.That(debit.State, Is.EqualTo(state));

        Assert.That(await Known(debit.BookingReference), Is.EqualTo(new[] { Expected(inward, endToEndId: null, reference, "FOCR") }));
    }

    [Test]
    public async Task What_is_known_of_the_credit_and_of_a_payment_instruction_is_as_before()
    {
        var inward = await Arrives();
        await SendBack(ReturnFor(inward), inward);
        var payment = Instruction();
        await Take(payment);
        var debit = (await InStore(payment))!.Bookings.Single().BookingReference;

        Assert.That(await Known(inward.Credit.Text, debit), Is.EqualTo(new[]
        {
            Expected(inward, null, "INV 20417", null) with { Direction = Direction.Credit, Returns = null },
            new Said(payment.Account.Text, Direction.Debit, Nzd(600m), payment.InstructionId, "Harbour Supplies Ltd", "06-0501-0987654-001", "Order 88", null, null),
        }));
    }

    [Test]
    public async Task Three_references_get_three_answers_in_the_order_asked()
    {
        var (sentBack, recalled) = (await Arrives(), await Arrives());
        var instruction = ReturnFor(sentBack);
        await SendBack(instruction, sentBack);
        await Recall(NewRequest(), recalled.Id);

        Assert.That(
            await Known((await InStore(recalled)).ReturnDebits.Single().BookingReference, "MB-" + new string('0', 32), (await InStore(sentBack)).ReturnDebits.Single().BookingReference),
            Is.EqualTo(new[] { Expected(recalled, null, "INV 20417", "FOCR"), null, Expected(sentBack, instruction.InstructionId, "INV 20417", "MS02") }));
    }

    private static BookingAnswer AnswerFor(string state) => state switch { "asking" => OutOfReach, "booked" => Booked, _ => Refused };

    private static Said Expected(Arrived inward, string? endToEndId, string? reference, string? reason) => new(
        inward.Payment.Account.Text, Direction.Debit, Nzd(250m), endToEndId, "Aroha Ngāta", "12-3456-0123456-000", reference, inward.Credit.Text, reason);

    private async Task<IReadOnlyList<Said?>> Known(params string[] references)
    {
        IReadOnlyList<KnownBooking?> known = [];
        Assert.That(async () => known = await new KnownBookings(Contexts).Of([.. references.Select(BookingReference.Of)], CancellationToken.None), Throws.Nothing);
        return
        [
            .. known.Select(of => of is null ? null : new Said(
                of.Account.Text, of.Direction, of.Amount, of.EndToEndId, of.Counterparty.Name, of.Counterparty.Account, of.Reference, of.Returns?.Text, of.ReturnReason?.Code)),
        ];
    }
}
