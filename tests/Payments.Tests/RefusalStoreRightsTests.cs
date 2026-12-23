using System.Security.Cryptography;
using MyBank.Payments.Tests.Support;
using MyBank.Testing;
using static MyBank.Payments.Tests.Support.Statements;

namespace MyBank.Payments.Tests;

/// <summary>
/// CH10 R41: what the database keeps of a refused credit, a refused return debit and what a backend last said, whatever the
/// code does. Each test is connected as the module login and writes its rows itself.
/// </summary>
public sealed class RefusalStoreRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const string At = "'2026-12-23T09:30:00+00:00'";

    private static readonly string[] OfACredit = ["accountClosed", "accountBlocked", "unknownAccount", "currencyDiffers"];
    private static readonly string[] OfADebit = ["insufficientFunds", .. OfACredit];

    private string _store = string.Empty;

    [SetUp]
    public async Task OpenTheStore() => _store = (await TestRun.SharedDatabase()).Payments;

    [TestCaseSource(nameof(OfACredit))]
    public async Task A_clearing_booking_ends_refused_with_a_reason(string reason)
    {
        var (booking, _) = await SettlingBooking();

        await Succeeds(EndClearing(booking, "refused", $"N'{reason}'"));
    }

    [TestCase("refused", "NULL", TestName = "A refused credit with no reason is not taken")]
    [TestCase("refused", "N'insufficientFunds'", TestName = "A credit refused for lack of money is not taken")]
    [TestCase("booked", "N'accountClosed'", TestName = "A booked credit with a reason is not taken")]
    [TestCase("settling", "N'accountClosed'", TestName = "A settling credit with a reason is not taken")]
    [TestCase("ended", "NULL", TestName = "A clearing booking in a state that is none is not taken")]
    public async Task A_clearing_booking_has_what_belongs_to_its_state(string state, string reason)
    {
        var (booking, _) = await SettlingBooking();

        Assert.That(await ErrorOf(_store, EndClearing(booking, state, reason)), Is.EqualTo(ConstraintBroken));
    }

    [Test]
    public async Task A_refused_credit_has_a_window()
    {
        var booking = await CreditOfAnInwardPayment();

        Assert.That(
            await ErrorOf(_store, $"INSERT INTO payments.ClearingBooking (BookingReference, State, Since, RefusalReason) VALUES (N'{booking}', N'refused', {At}, N'accountClosed')"),
            Is.EqualTo(ConstraintBroken));
    }

    [Test]
    public async Task A_return_debit_is_refused_with_each_reason_and_with_none()
    {
        foreach (var reason in OfADebit.Select(reason => $"N'{reason}'").Append("NULL"))
        {
            await Succeeds(ReturnDebit(await AskingDebit(), "refused", reason));
        }
    }

    [Test]
    public async Task A_return_debit_has_a_reason_only_when_it_is_refused_and_one_of_five()
    {
        Assert.That(await ErrorOf(_store, ReturnDebit(await AskingDebit(), "asking", "N'accountClosed'")), Is.EqualTo(ConstraintBroken), "asking with a reason");
        Assert.That(await ErrorOf(_store, ReturnDebit(await AskingDebit(), "booked", "N'accountClosed'")), Is.EqualTo(ConstraintBroken), "booked with a reason");
        Assert.That(await ErrorOf(_store, ReturnDebit(await AskingDebit(), "refused", "N'dormant'")), Is.EqualTo(ConstraintBroken), "a reason that is none");
    }

    [Test]
    public async Task What_a_backend_last_said_changes_and_is_never_removed()
    {
        var booking = await CreditOfAnInwardPayment();
        await Succeeds(Wait(booking));

        await Succeeds($"UPDATE payments.BookingWait SET Times = Times + 1, LastAt = {At}, LastReason = N'gone' WHERE BookingReference = N'{booking}'");
        Assert.That(await ErrorOf(_store, $"DELETE FROM payments.BookingWait WHERE BookingReference = N'{booking}'"), Is.EqualTo(PermissionDenied));
    }

    [Test]
    public async Task What_a_backend_last_said_is_of_a_booking_and_has_a_count_and_a_text()
    {
        Assert.That(await ErrorOf(_store, Wait(await CreditOfAnInwardPayment(), times: 0)), Is.EqualTo(ConstraintBroken), "never");
        Assert.That(await ErrorOf(_store, Wait(await CreditOfAnInwardPayment(), reason: "")), Is.EqualTo(ConstraintBroken), "no text");
        Assert.That(await ErrorOf(_store, Wait("MB-" + Drawn())), Is.EqualTo(ConstraintBroken), "no booking");
    }

    private static string Drawn() => RandomNumberGenerator.GetHexString(32, lowercase: true);

    private async Task Succeeds(string statement) => Assert.That(await ErrorOf(_store, statement), Is.Null, statement);

    private async Task<string> InwardPayment()
    {
        var id = Drawn();
        await Succeeds(
            "INSERT INTO payments.InwardPayment (InwardPaymentId, RequestId, AccountNumber, Amount, Currency, PayerName, PayerAccount, InjectedBy, InjectedAt) "
            + $"VALUES (N'{id}', N'{Drawn()}', N'99-0001-0000002-000', 250.00, 'NZD', N'Aroha Ngata', N'12-3456-0123456-000', N'ana', {At})");
        return id;
    }

    private async Task<string> Booking(string inward, string direction)
    {
        var reference = "MB-" + Drawn();
        await Succeeds($"INSERT INTO payments.Booking (BookingReference, InwardPaymentId, Direction, RecordedAt) VALUES (N'{reference}', N'{inward}', N'{direction}', {At})");
        return reference;
    }

    private async Task<string> CreditOfAnInwardPayment() => await Booking(await InwardPayment(), "credit");

    /// <summary>A clearing booking that a window has taken.</summary>
    private async Task<(string Booking, int Window)> SettlingBooking()
    {
        var request = Drawn();
        await Succeeds($"INSERT INTO payments.SettlementWindow (RequestId, RequestedBy, RequestedAt, State, CutOffAt) VALUES (N'{request}', N'ana', {At}, N'settling', {At})");
        var window = (int)(await Scalar(_store, $"SELECT WindowNumber FROM payments.SettlementWindow WHERE RequestId = N'{request}'"))!;
        var booking = await CreditOfAnInwardPayment();
        await Succeeds($"INSERT INTO payments.ClearingBooking (BookingReference, State, WindowNumber, Since) VALUES (N'{booking}', N'settling', {window}, {At})");
        return (booking, window);
    }

    /// <summary>A return debit that a backend is asked for, of an inward payment of its own.</summary>
    private async Task<string> AskingDebit()
    {
        var inward = await InwardPayment();
        var booking = await Booking(inward, "debit");
        await Succeeds($"INSERT INTO payments.ReturnDebit (BookingReference, InwardPaymentId, State, Since) VALUES (N'{booking}', N'{inward}', N'asking', {At})");
        return booking;
    }

    private static string EndClearing(string booking, string state, string reason) =>
        $"UPDATE payments.ClearingBooking SET State = N'{state}', RefusalReason = {reason} WHERE BookingReference = N'{booking}'";

    private static string ReturnDebit(string booking, string state, string reason) =>
        $"UPDATE payments.ReturnDebit SET State = N'{state}', RefusalReason = {reason} WHERE BookingReference = N'{booking}'";

    private static string Wait(string booking, int times = 1, string reason = "no answer within 30 seconds") =>
        $"INSERT INTO payments.BookingWait (BookingReference, Times, LastAt, LastReason) VALUES (N'{booking}', {times}, {At}, N'{reason}')";
}
