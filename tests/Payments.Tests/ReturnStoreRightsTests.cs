using System.Security.Cryptography;
using MyBank.Payments.Tests.Support;
using MyBank.Testing;
using static MyBank.Payments.Tests.Support.Statements;

namespace MyBank.Payments.Tests;

/// <summary>
/// CH6 R31 and R32: what the database keeps of a return instruction, a recall and a return debit, whatever the code does.
/// Each test is connected as the module login and writes its rows itself.
/// </summary>
public sealed class ReturnStoreRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const int IndexBroken = 2601;
    private const string At = "'2026-12-23T09:30:00+00:00'";

    private string _store = string.Empty;

    [SetUp]
    public async Task OpenTheStore() => _store = (await TestRun.SharedDatabase()).Payments;

    [Test]
    public async Task What_was_received_of_a_return_instruction_and_a_recall_are_never_changed_or_removed()
    {
        var payment = await ReturnInstruction();
        var inward = await InwardPayment();
        await Succeeds(Recall(inward, Drawn()));

        foreach (var (table, column, key) in new[] { ("PaymentInstruction", "ReturnOf", $"PaymentId = N'{payment}'"), ("Recall", "RequestedBy", $"InwardPaymentId = N'{inward}'") })
        {
            Assert.That(await ErrorOf(_store, $"UPDATE payments.{table} SET {column} = {column} WHERE {key}"), Is.EqualTo(PermissionDenied), $"update {table}");
            Assert.That(await ErrorOf(_store, $"DELETE FROM payments.{table} WHERE {key}"), Is.EqualTo(PermissionDenied), $"delete {table}");
        }
    }

    [Test]
    public async Task A_return_debit_changes_its_state_and_is_never_removed()
    {
        var inward = await InwardPayment();
        var debit = await RecallDebit(inward);
        await Succeeds(ReturnDebit(debit, inward, "asking"));

        await Succeeds(ChangeState(debit, "booked"));
        Assert.That(await ErrorOf(_store, $"DELETE FROM payments.ReturnDebit WHERE BookingReference = N'{debit}'"), Is.EqualTo(PermissionDenied));
    }

    [Test]
    public async Task A_payment_instruction_is_taken_as_before()
    {
        var id = Drawn();
        await Succeeds(PaymentInstruction(id, Drawn(), Drawn()));
        await Succeeds($"INSERT INTO payments.Booking (BookingReference, PaymentId, Direction, RecordedAt) VALUES (N'{Reference()}', N'{id}', N'debit', {At})");
        await Succeeds($"INSERT INTO payments.PaymentState (PaymentId, State, Since) VALUES (N'{id}', N'received', {At})");
        await Succeeds($"INSERT INTO payments.PaymentAnswer (PaymentId, Answer, AnsweredAt, AnsweredBy) VALUES (N'{id}', N'accepted', {At}, N'request')");
    }

    private static IEnumerable<TestCaseData> OtherKinds()
    {
        yield return Case("A return instruction with an amount", ReturnInstruction(Drawn(), Drawn(), Drawn(), amount: "250.00", currency: "'NZD'"));
        yield return Case("A return instruction with a payee", ReturnInstruction(Drawn(), Drawn(), Drawn(), payee: "N'Aroha'"));
        yield return Case("A return instruction with a reference", ReturnInstruction(Drawn(), Drawn(), Drawn(), reference: "N'INV 20417'"));
        yield return Case("A return instruction with an empty entry id", ReturnInstruction(Drawn(), Drawn(), Drawn(), returnOf: ""));
        yield return Case("A payment instruction with no payee", PaymentInstruction(Drawn(), Drawn(), Drawn(), payeeName: "NULL"));
        yield return Case("A payment instruction with an empty name of the payee", PaymentInstruction(Drawn(), Drawn(), Drawn(), payeeName: "N''"));
        yield return Case("A payment instruction of zero", PaymentInstruction(Drawn(), Drawn(), Drawn(), amount: "0"));
        yield return Case("A payment instruction with the booking of an entry", PaymentInstruction(Drawn(), Drawn(), Drawn(), returnOfBooking: "N'MB-1'"));

        static TestCaseData Case(string name, string statement) => new TestCaseData(statement).SetName(name + " is refused");
    }

    [TestCaseSource(nameof(OtherKinds))]
    public async Task An_instruction_is_of_one_kind_or_the_other(string statement) => Assert.That(await ErrorOf(_store, statement), Is.EqualTo(ConstraintBroken));

    [Test]
    public async Task An_instruction_id_is_there_once_among_both_kinds()
    {
        var (customer, instruction) = (Drawn(), Drawn());
        await Succeeds(PaymentInstruction(Drawn(), customer, instruction));

        Assert.That(await ErrorOf(_store, ReturnInstruction(Drawn(), customer, instruction)), Is.EqualTo(KeyBroken));
    }

    [Test]
    public async Task An_inward_payment_is_recalled_once_and_a_request_id_is_there_once()
    {
        var (inward, other, request) = (await InwardPayment(), await InwardPayment(), Drawn());
        await Succeeds(Recall(inward, request));
        await RecallDebit(inward);

        Assert.That(await ErrorOf(_store, Recall(inward, Drawn())), Is.EqualTo(KeyBroken), "a second recall of the inward payment");
        Assert.That(await ErrorOf(_store, Recall(other, request)), Is.EqualTo(KeyBroken), "a second recall under the request id");
        Assert.That(await ErrorOf(_store, Booking(Reference(), inward)), Is.EqualTo(IndexBroken), "a second debit of the inward payment");
    }

    [Test]
    public async Task A_return_debit_has_a_booking_and_one_of_three_states()
    {
        var inward = await InwardPayment();

        Assert.That(await ErrorOf(_store, ReturnDebit(Reference(), inward, "asking")), Is.EqualTo(ConstraintBroken), "no booking");
        Assert.That(await ErrorOf(_store, ReturnDebit(await RecallDebit(inward), inward, "done")), Is.EqualTo(ConstraintBroken), "another state");
    }

    [Test]
    public async Task Of_one_inward_payment_one_return_debit_at_most_is_not_refused()
    {
        var inward = await InwardPayment();
        var (first, second) = (await RecallDebit(inward), await DebitOfAReturnInstruction());
        await Succeeds(ReturnDebit(first, inward, "asking"));

        Assert.That(await ErrorOf(_store, ReturnDebit(second, inward, "asking")), Is.EqualTo(IndexBroken), "while the first is asking");
        await Succeeds(ChangeState(first, "booked"));
        Assert.That(await ErrorOf(_store, ReturnDebit(second, inward, "asking")), Is.EqualTo(IndexBroken), "after the first is booked");
    }

    [Test]
    public async Task After_a_refused_return_debit_another_is_taken_and_the_first_cannot_ask_again()
    {
        var inward = await InwardPayment();
        var (first, second) = (await RecallDebit(inward), await DebitOfAReturnInstruction());
        await Succeeds(ReturnDebit(first, inward, "asking"));
        await Succeeds(ChangeState(first, "refused"));

        await Succeeds(ReturnDebit(second, inward, "asking"));

        Assert.That(await ErrorOf(_store, ChangeState(first, "asking")), Is.EqualTo(IndexBroken));
    }

    private static string Drawn() => RandomNumberGenerator.GetHexString(32, lowercase: true);

    private static string Reference() => "MB-" + Drawn();

    private async Task Succeeds(string statement) => Assert.That(await ErrorOf(_store, statement), Is.Null, statement);

    private async Task<string> InwardPayment()
    {
        var id = Drawn();
        await Succeeds(
            "INSERT INTO payments.InwardPayment (InwardPaymentId, RequestId, AccountNumber, Amount, Currency, PayerName, PayerAccount, Reference, InjectedBy, InjectedAt) "
            + $"VALUES (N'{id}', N'{Drawn()}', N'99-0001-0000002-000', 250.00, 'NZD', N'Aroha Ngata', N'12-3456-0123456-000', N'INV 20417', N'ana', {At})");
        return id;
    }

    private async Task<string> ReturnInstruction()
    {
        var id = Drawn();
        await Succeeds(ReturnInstruction(id, Drawn(), Drawn()));
        return id;
    }

    /// <summary>The booking of the debit of a recall: a debit for the inward payment.</summary>
    private async Task<string> RecallDebit(string inward)
    {
        var reference = Reference();
        await Succeeds(Booking(reference, inward));
        return reference;
    }

    /// <summary>The booking of the debit of a return instruction: a debit for the instruction.</summary>
    private async Task<string> DebitOfAReturnInstruction()
    {
        var reference = Reference();
        await Succeeds($"INSERT INTO payments.Booking (BookingReference, PaymentId, Direction, RecordedAt) VALUES (N'{reference}', N'{await ReturnInstruction()}', N'debit', {At})");
        return reference;
    }

    private static string PaymentInstruction(string id, string customer, string instruction, string amount = "600.00", string payeeName = "N'Harbour Supplies Ltd'", string returnOfBooking = "NULL") =>
        "INSERT INTO payments.PaymentInstruction (PaymentId, CorporateCustomerId, InstructionId, AccountNumber, Amount, Currency, PayeeName, PayeeAccount, Reference, ReturnOfBooking, ReceivedAt) "
        + $"VALUES (N'{id}', N'{customer}', N'{instruction}', N'99-0001-0000002-000', {amount}, 'NZD', {payeeName}, N'06-0501-0987654-001', N'Order 88', {returnOfBooking}, {At})";

    private static string ReturnInstruction(
        string id, string customer, string instruction, string returnOf = "1678360789cf84139e88815b3e10fd19", string amount = "NULL", string currency = "NULL", string payee = "NULL", string reference = "NULL") =>
        "INSERT INTO payments.PaymentInstruction (PaymentId, CorporateCustomerId, InstructionId, AccountNumber, Amount, Currency, PayeeName, PayeeAccount, Reference, ReturnOf, ReturnOfBooking, ReceivedAt) "
        + $"VALUES (N'{id}', N'{customer}', N'{instruction}', N'99-0001-0000002-000', {amount}, {currency}, {payee}, {payee}, {reference}, N'{returnOf}', N'{Reference()}', {At})";

    private static string Booking(string reference, string inward) =>
        $"INSERT INTO payments.Booking (BookingReference, InwardPaymentId, Direction, RecordedAt) VALUES (N'{reference}', N'{inward}', N'debit', {At})";

    private static string Recall(string inward, string request) =>
        $"INSERT INTO payments.Recall (InwardPaymentId, RequestId, RequestedBy, RequestedAt) VALUES (N'{inward}', N'{request}', N'ana', {At})";

    private static string ReturnDebit(string reference, string inward, string state) =>
        $"INSERT INTO payments.ReturnDebit (BookingReference, InwardPaymentId, State, Since) VALUES (N'{reference}', N'{inward}', N'{state}', {At})";

    private static string ChangeState(string reference, string state) => $"UPDATE payments.ReturnDebit SET State = N'{state}' WHERE BookingReference = N'{reference}'";
}
