using System.Security.Cryptography;
using MyBank.Payments.Tests.Support;
using MyBank.Testing;
using static MyBank.Payments.Tests.Support.Statements;

namespace MyBank.Payments.Tests;

/// <summary>
/// CH5 R26 and R27: what the database keeps of simulated clearing, whatever the code does. Each test is connected as the
/// module login and writes its rows itself.
/// </summary>
public sealed class ClearingStoreRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const int IndexBroken = 2601;
    private const string At = "'2026-12-22T09:30:00+00:00'";

    private string _store = string.Empty;

    [SetUp]
    public async Task OpenTheStore() => _store = (await TestRun.SharedDatabase()).Payments;

    [Test]
    public async Task An_inward_payment_and_a_return_are_never_changed_or_removed()
    {
        var inward = await InwardPayment();
        var payment = await Instruction();
        await Succeeds(Return(payment, Drawn()));

        foreach (var (table, column, key) in new[] { ("InwardPayment", "PayerName", $"InwardPaymentId = N'{inward}'"), ("OutwardReturn", "ReturnReason", $"PaymentId = N'{payment}'") })
        {
            Assert.That(await ErrorOf(_store, $"UPDATE payments.{table} SET {column} = {column} WHERE {key}"), Is.EqualTo(PermissionDenied), $"update {table}");
            Assert.That(await ErrorOf(_store, $"DELETE FROM payments.{table} WHERE {key}"), Is.EqualTo(PermissionDenied), $"delete {table}");
        }
    }

    [Test]
    public async Task A_window_and_a_clearing_booking_change_their_state_and_are_never_removed()
    {
        var window = await Window();
        var booking = await Booking(inwardPaymentId: await InwardPayment());
        await Succeeds(ClearingBooking(booking, "waiting", null));

        await Succeeds($"UPDATE payments.SettlementWindow SET State = N'settling', CutOffAt = {At} WHERE WindowNumber = {window}");
        await Succeeds($"UPDATE payments.ClearingBooking SET State = N'settling', WindowNumber = {window} WHERE BookingReference = N'{booking}'");
        Assert.That(await ErrorOf(_store, $"DELETE FROM payments.ClearingBooking WHERE BookingReference = N'{booking}'"), Is.EqualTo(PermissionDenied));

        // A window of its own: the one above has a booking, and its key would refuse the removal.
        var empty = await Window();
        Assert.That(await ErrorOf(_store, $"DELETE FROM payments.SettlementWindow WHERE WindowNumber = {empty}"), Is.EqualTo(PermissionDenied));
    }

    [Test]
    public async Task A_request_id_is_there_once_for_each_kind_of_request()
    {
        var request = Drawn();
        await Succeeds(Window(request));
        await Succeeds(InwardPayment(Drawn(), request));
        await Succeeds(Return(await Instruction(), request));

        Assert.That(await ErrorOf(_store, Window(request)), Is.EqualTo(KeyBroken));
        Assert.That(await ErrorOf(_store, InwardPayment(Drawn(), request)), Is.EqualTo(KeyBroken));
        Assert.That(await ErrorOf(_store, Return(await Instruction(), request)), Is.EqualTo(KeyBroken));
    }

    [Test]
    public async Task A_payment_comes_back_once()
    {
        var payment = await Instruction();
        await Succeeds(Return(payment, Drawn()));

        Assert.That(await ErrorOf(_store, Return(payment, Drawn())), Is.EqualTo(KeyBroken));
    }

    [Test]
    public async Task An_instruction_has_one_debit_and_one_credit_and_an_inward_payment_has_one_credit()
    {
        var payment = await Instruction();
        var (inward, other) = (await InwardPayment(), await InwardPayment());
        await Booking(paymentId: payment, direction: "debit");
        await Booking(paymentId: payment, direction: "credit");
        await Booking(inwardPaymentId: inward, direction: "credit");
        await Booking(inwardPaymentId: other, direction: "credit");

        Assert.That(await ErrorOf(_store, Booking(Reference(), payment, null, "credit")), Is.EqualTo(IndexBroken), "a second credit of an instruction");
        Assert.That(await ErrorOf(_store, Booking(Reference(), null, inward, "credit")), Is.EqualTo(IndexBroken), "a second credit of an inward payment");
    }

    [Test]
    public async Task A_booking_has_one_parent_and_a_clearing_booking_has_a_booking()
    {
        Assert.That(await ErrorOf(_store, Booking(Reference(), null, null, "credit")), Is.EqualTo(ConstraintBroken), "no parent");
        Assert.That(await ErrorOf(_store, Booking(Reference(), await Instruction(), await InwardPayment(), "credit")), Is.EqualTo(ConstraintBroken), "two parents");
        Assert.That(await ErrorOf(_store, ClearingBooking(Reference(), "waiting", null)), Is.EqualTo(ConstraintBroken), "no booking");
    }

    [Test]
    public async Task A_state_has_what_belongs_to_it_and_nothing_else()
    {
        var window = await Window();
        var booking = await Booking(inwardPaymentId: await InwardPayment());
        var payment = await Instruction();
        await Succeeds(State(payment, "accepted", null));

        Assert.That(await ErrorOf(_store, ClearingBooking(booking, "settling", null)), Is.EqualTo(ConstraintBroken), "settling with no window");
        Assert.That(await ErrorOf(_store, ClearingBooking(booking, "waiting", window)), Is.EqualTo(ConstraintBroken), "waiting with a window");
        Assert.That(await ErrorOf(_store, $"UPDATE payments.SettlementWindow SET State = N'settled', CutOffAt = {At} WHERE WindowNumber = {window}"), Is.EqualTo(ConstraintBroken), "settled with no settling time");
        Assert.That(await ErrorOf(_store, ChangeState(payment, "sent", null)), Is.EqualTo(ConstraintBroken), "sent with no window");
        Assert.That(await ErrorOf(_store, ChangeState(payment, "accepted", window)), Is.EqualTo(ConstraintBroken), "accepted with a window");
        Assert.That(await ErrorOf(_store, ChangeState(payment, "settled", window)), Is.EqualTo(ConstraintBroken), "a state of a window");
        await Succeeds(ChangeState(payment, "sent", window));
        await Succeeds(ChangeState(payment, "returned", window));
    }

    [Test]
    public async Task An_inward_payment_has_an_amount_above_zero_and_a_payer()
    {
        Assert.That(await ErrorOf(_store, InwardPayment(Drawn(), Drawn(), amount: "0")), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(_store, InwardPayment(Drawn(), Drawn(), payerName: "")), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(_store, InwardPayment(Drawn(), "")), Is.EqualTo(ConstraintBroken));
    }

    private static string Drawn() => RandomNumberGenerator.GetHexString(32, lowercase: true);

    private static string Reference() => "MB-" + Drawn();

    private static string Quoted(string? text) => text is null ? "NULL" : $"N'{text}'";

    private async Task Succeeds(string statement) => Assert.That(await ErrorOf(_store, statement), Is.Null, statement);

    private async Task<int> Window()
    {
        var request = Drawn();
        await Succeeds(Window(request));
        return (int)(await Scalar(_store, $"SELECT WindowNumber FROM payments.SettlementWindow WHERE RequestId = N'{request}'"))!;
    }

    private async Task<string> InwardPayment()
    {
        var id = Drawn();
        await Succeeds(InwardPayment(id, Drawn()));
        return id;
    }

    private async Task<string> Instruction()
    {
        var id = Drawn();
        await Succeeds(
            "INSERT INTO payments.PaymentInstruction (PaymentId, CorporateCustomerId, InstructionId, AccountNumber, Amount, Currency, PayeeName, PayeeAccount, Reference, ReceivedAt) "
            + $"VALUES (N'{id}', N'{Drawn()}', N'{Drawn()}', N'99-0001-0000002-000', 600.00, 'NZD', N'Harbour Supplies Ltd', N'06-0501-0987654-001', N'Order 88', {At})");
        return id;
    }

    private async Task<string> Booking(string? paymentId = null, string? inwardPaymentId = null, string direction = "credit")
    {
        var reference = Reference();
        await Succeeds(Booking(reference, paymentId, inwardPaymentId, direction));
        return reference;
    }

    private static string Window(string request) =>
        $"INSERT INTO payments.SettlementWindow (RequestId, RequestedBy, RequestedAt, State) VALUES (N'{request}', N'ana', {At}, N'requested')";

    private static string InwardPayment(string id, string request, string amount = "250.00", string payerName = "Aroha Ngata") =>
        "INSERT INTO payments.InwardPayment (InwardPaymentId, RequestId, AccountNumber, Amount, Currency, PayerName, PayerAccount, Reference, InjectedBy, InjectedAt) "
        + $"VALUES (N'{id}', N'{request}', N'99-0001-0000002-000', {amount}, 'NZD', N'{payerName}', N'12-3456-0123456-000', N'INV 20417', N'ana', {At})";

    private static string Return(string paymentId, string request) =>
        $"INSERT INTO payments.OutwardReturn (PaymentId, RequestId, ReturnReason, RequestedBy, RequestedAt) VALUES (N'{paymentId}', N'{request}', N'AC04', N'ana', {At})";

    private static string Booking(string reference, string? paymentId, string? inwardPaymentId, string direction) =>
        "INSERT INTO payments.Booking (BookingReference, PaymentId, InwardPaymentId, Direction, RecordedAt) "
        + $"VALUES (N'{reference}', {Quoted(paymentId)}, {Quoted(inwardPaymentId)}, N'{direction}', {At})";

    private static string ClearingBooking(string reference, string state, int? window) =>
        $"INSERT INTO payments.ClearingBooking (BookingReference, State, WindowNumber, Since) VALUES (N'{reference}', N'{state}', {window?.ToString() ?? "NULL"}, {At})";

    private static string State(string paymentId, string state, int? window) =>
        $"INSERT INTO payments.PaymentState (PaymentId, State, Since, WindowNumber) VALUES (N'{paymentId}', N'{state}', {At}, {window?.ToString() ?? "NULL"})";

    private static string ChangeState(string paymentId, string state, int? window) =>
        $"UPDATE payments.PaymentState SET State = N'{state}', WindowNumber = {window?.ToString() ?? "NULL"} WHERE PaymentId = N'{paymentId}'";
}
