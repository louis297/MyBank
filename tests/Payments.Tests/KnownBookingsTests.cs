using Microsoft.Data.SqlClient;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;
using MyBank.Platform;

namespace MyBank.Payments.Tests;

/// <summary>CH4 R26: what the payments module knows of a booking.</summary>
public sealed class KnownBookingsTests : PaymentsFixture
{
    private static readonly BookingReference Nobodys = BookingReference.Of(BookingReference.Prefix + new string('0', BookingReference.Digits));

    [Test]
    public async Task Of_the_debit_of_an_instruction_it_knows_the_account_the_amount_and_whom_it_pays()
    {
        var instruction = Instruction();

        await Take(instruction);

        Assert.That(await Known(Backend.Asked.Single().Reference), Is.EqualTo(new[] { Expected(instruction) }));
    }

    [Test]
    public async Task An_instruction_with_no_reference_has_none()
    {
        var instruction = Instruction() with { Reference = null };

        await Take(instruction);

        Assert.That(await Known(Backend.Asked.Single().Reference), Is.EqualTo(new[] { Expected(instruction) }));
    }

    [Test]
    public async Task It_is_known_while_the_instruction_is_received_and_when_it_is_rejected()
    {
        var instruction = Instruction();
        Backend.Answer = new BookingAnswer.TryAgainLater("no answer in this test");
        await Take(instruction);
        var received = await Known(Backend.Asked[0].Reference);
        Backend.Answer = new BookingAnswer.Refused(RefusalReason.InsufficientFunds);
        await Take(instruction);
        var rejected = await Known(Backend.Asked[0].Reference);

        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("rejected"));
        Assert.That(received, Is.EqualTo(new[] { Expected(instruction) }));
        Assert.That(rejected, Is.EqualTo(received));
    }

    [Test]
    public async Task For_each_reference_there_is_an_answer_in_the_order_asked()
    {
        var (first, second) = (Instruction(), Instruction());
        await Take(first);
        await Take(second);
        var asked = Backend.Asked.Select(booking => booking.Reference).ToList();

        Assert.That(await Known(asked[1], Nobodys, asked[0]), Is.EqualTo(new[] { Expected(second), null, Expected(first) }));
        Assert.That(await Known(Nobodys), Is.EqualTo(new KnownBooking?[] { null }));
        Assert.That(await Known(), Is.Empty);
    }

    [Test]
    public async Task It_waits_for_nobody_who_is_at_work_on_the_instruction()
    {
        var instruction = Instruction();
        await Take(instruction);
        var id = (await TheOne()).Record.PaymentId;
        await using var connection = new SqlConnection(Store);
        await connection.OpenAsync();
        await using var held = await SessionLock.TryTake(connection, Answering.LockName(id), CancellationToken.None);
        Assert.That(held, Is.Not.Null);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var update = new SqlCommand("UPDATE payments.PaymentState SET State = State WHERE PaymentId = @id", connection, transaction);
        update.Parameters.AddWithValue("@id", id);
        Assert.That(await update.ExecuteNonQueryAsync(), Is.EqualTo(1));

        var known = await Known(Backend.Asked.Single().Reference).WaitAsync(TimeSpan.FromSeconds(4));

        Assert.That(known, Is.EqualTo(new[] { Expected(instruction) }));
    }

    private Task<IReadOnlyList<KnownBooking?>> Known(params BookingReference[] references) => new KnownBookings(Contexts).Of(references, CancellationToken.None);

    private static KnownBooking Expected(PaymentInstruction instruction) => new(
        instruction.Account,
        Direction.Debit,
        instruction.Amount,
        instruction.InstructionId,
        new Counterparty("Harbour Supplies Ltd", "06-0501-0987654-001"),
        instruction.Reference,
        Returns: null,
        ReturnReason: null);
}
