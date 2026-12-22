using System.Security.Cryptography;
using MyBank.Payments.Tests.Support;
using MyBank.Testing;
using static MyBank.Payments.Tests.Support.Statements;

namespace MyBank.Payments.Tests;

/// <summary>
/// CH4 R16, R27 and R28: what the database keeps of an instruction, whatever the code does. Each test is connected as
/// the module login and writes its rows itself.
/// </summary>
public sealed class StoreRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const int IndexBroken = 2601;
    private const string At = "'2026-12-22T09:30:00+00:00'";

    [Test]
    public async Task What_was_received_the_booking_and_the_answer_are_never_changed_or_removed_and_the_state_changes()
    {
        var store = (await TestRun.SharedDatabase()).Payments;
        var id = await Recorded(store);
        await Succeeds(store, Booking(id));
        await Succeeds(store, Answer(id, "accepted", null));

        foreach (var (table, column) in new[] { ("PaymentInstruction", "PayeeName"), ("Booking", "Direction"), ("PaymentAnswer", "AnsweredBy") })
        {
            Assert.That(await ErrorOf(store, $"UPDATE payments.{table} SET {column} = {column} WHERE PaymentId = N'{id}'"), Is.EqualTo(PermissionDenied), $"update {table}");
            Assert.That(await ErrorOf(store, $"DELETE FROM payments.{table} WHERE PaymentId = N'{id}'"), Is.EqualTo(PermissionDenied), $"delete {table}");
        }

        await Succeeds(store, $"UPDATE payments.PaymentState SET State = N'accepted' WHERE PaymentId = N'{id}'");
        Assert.That(await ErrorOf(store, $"DELETE FROM payments.PaymentState WHERE PaymentId = N'{id}'"), Is.EqualTo(PermissionDenied));
        Assert.That(await Scalar(store, $"SELECT State FROM payments.PaymentState WHERE PaymentId = N'{id}'"), Is.EqualTo("accepted"));
    }

    [Test]
    public async Task A_corporate_customer_has_an_instruction_id_once_and_another_has_it_too()
    {
        var store = (await TestRun.SharedDatabase()).Payments;
        var (customer, instruction) = (Drawn(), Drawn());
        await Succeeds(store, Instruction(Drawn(), customer, instruction));

        Assert.That(await ErrorOf(store, Instruction(Drawn(), customer, instruction)), Is.EqualTo(KeyBroken));
        await Succeeds(store, Instruction(Drawn(), Drawn(), instruction));
    }

    [Test]
    public async Task An_instruction_has_one_answer_and_one_debit()
    {
        var store = (await TestRun.SharedDatabase()).Payments;
        var id = await Recorded(store);
        await Succeeds(store, Answer(id, "rejected", "AM04"));
        await Succeeds(store, Booking(id));

        Assert.That(await ErrorOf(store, Answer(id, "accepted", null)), Is.EqualTo(KeyBroken));
        Assert.That(await ErrorOf(store, Booking(id)), Is.EqualTo(IndexBroken));
    }

    [Test]
    public async Task A_rejection_has_a_reason_and_an_acceptance_has_none()
    {
        var store = (await TestRun.SharedDatabase()).Payments;
        var id = await Recorded(store);

        Assert.That(await ErrorOf(store, Answer(id, "rejected", null)), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(store, Answer(id, "accepted", "AM04")), Is.EqualTo(ConstraintBroken));
    }

    [Test]
    public async Task The_database_refuses_an_amount_of_zero_an_unknown_state_and_a_booking_of_no_instruction()
    {
        var store = (await TestRun.SharedDatabase()).Payments;
        var id = await Recorded(store);

        Assert.That(await ErrorOf(store, Instruction(Drawn(), Drawn(), Drawn(), amount: "0")), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(store, $"UPDATE payments.PaymentState SET State = N'pending' WHERE PaymentId = N'{id}'"), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(store, Booking(Drawn())), Is.EqualTo(ConstraintBroken));
    }

    [Test]
    public async Task The_database_refuses_an_empty_text_and_takes_one_of_spaces()
    {
        var store = (await TestRun.SharedDatabase()).Payments;

        Assert.That(await ErrorOf(store, Instruction(Drawn(), Drawn(), "")), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(store, Instruction(Drawn(), Drawn(), Drawn(), payeeName: "")), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(store, Instruction(Drawn(), Drawn(), Drawn(), payeeAccount: "")), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(store, Instruction(Drawn(), Drawn(), Drawn(), reference: "")), Is.EqualTo(ConstraintBroken));

        // The contract's Text takes a space, and nothing is trimmed (R11).
        await Succeeds(store, Instruction(Drawn(), Drawn(), Drawn(), payeeName: " ", payeeAccount: " ", reference: "  "));
    }

    [Test]
    public async Task The_module_login_reads_no_table_of_another_module()
    {
        var store = (await TestRun.SharedDatabase()).Payments;

        Assert.That(await ErrorOf(store, "SELECT COUNT(*) FROM channels.StatementEntry"), Is.EqualTo(PermissionDenied));
    }

    /// <summary>An instruction with its state, received. Gives back its payment id.</summary>
    private static async Task<string> Recorded(string store)
    {
        var id = Drawn();
        await Succeeds(store, Instruction(id, Drawn(), Drawn()));
        await Succeeds(store, $"INSERT INTO payments.PaymentState (PaymentId, State, Since) VALUES (N'{id}', N'received', {At})");
        return id;
    }

    private static string Drawn() => RandomNumberGenerator.GetHexString(32, lowercase: true);

    private static async Task Succeeds(string store, string statement) => Assert.That(await ErrorOf(store, statement), Is.Null, statement);

    private static string Instruction(
        string id, string customer, string instruction, string amount = "600.00", string payeeName = "Harbour Supplies Ltd", string payeeAccount = "06-0501-0987654-001", string reference = "Order 88") =>
        "INSERT INTO payments.PaymentInstruction (PaymentId, CorporateCustomerId, InstructionId, AccountNumber, Amount, Currency, PayeeName, PayeeAccount, Reference, ReceivedAt) "
        + $"VALUES (N'{id}', N'{customer}', N'{instruction}', N'99-0001-0000002-000', {amount}, 'NZD', N'{payeeName}', N'{payeeAccount}', N'{reference}', {At})";

    private static string Booking(string id) =>
        $"INSERT INTO payments.Booking (BookingReference, PaymentId, Direction, RecordedAt) VALUES (N'MB-{Drawn()}', N'{id}', N'debit', {At})";

    private static string Answer(string id, string answer, string? reason) =>
        $"INSERT INTO payments.PaymentAnswer (PaymentId, Answer, RejectionReason, AnsweredAt, AnsweredBy) VALUES (N'{id}', N'{answer}', {(reason is null ? "NULL" : $"N'{reason}'")}, {At}, N'request')";
}
