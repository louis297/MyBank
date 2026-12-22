using MyBank.Backends.Fineract.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.FineractStandIn;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>CH4 R40: the booking reference on a movement, read from the transaction itself.</summary>
public sealed class BookingReferenceTests : AdapterFixture
{
    private const string Reference = "MB-5f7a0c1d2e3b4a5968778695a4b3c2d1";

    private static readonly DateOnly Today = new(2026, 12, 6);

    [TestCase("baseline/savingsaccounts_1_transactions_1", 1, 1, null, Description = "A generator reference.")]
    [TestCase("bookings/savingsaccounts_1_transactions_1989", 1, 1989, Canned.WithdrawnReference, Description = "A booking of the bank.")]
    [TestCase("baseline/savingsaccounts_8_transactions_1279", 8, 1279, null, Description = "No such member.")]
    public async Task A_canned_transaction_has_the_booking_reference_it_was_booked_under_or_none(string canned, long account, long transaction, string? expected)
    {
        Handler.ThenCanned(200, canned);

        var reference = await new FineractReads(CannedClient()).BookingReference(
            new FineractAccount(account, 3, Money.Of(0m, Currency.FromCode("NZD"))), transaction, CancellationToken.None);

        Assert.That(reference?.Text, Is.EqualTo(expected));
        Assert.That(Handler.Sent.Select(request => request.Url), Is.EqualTo(new[] { $"http://fineract.test/api/v1/savingsaccounts/{account}/transactions/{transaction}" }));
    }

    [TestCase("")]
    [TestCase("GEN-20261101-00105")]
    [TestCase("MB-5F7A0C1D2E3B4A5968778695A4B3C2D1")]
    [TestCase(Reference + "0")]
    public async Task Another_external_id_is_no_booking_reference(string externalId)
    {
        var bank = await OpenBank();
        bank.Account.Deposit(1m, externalId: externalId);

        Assert.That(References(await bank.Page()), Is.EqualTo(new string?[] { null }));
        Assert.That(bank.StandIn.Requests.Count(Bank.IsTransaction), Is.EqualTo(2), "once for each of the two pages");
    }

    [Test]
    public async Task Only_the_movement_the_adapter_booked_carries_a_reference_and_only_deposits_and_withdrawals_are_read()
    {
        var bank = await Booked();

        var page = await bank.OnePage();

        Assert.That(Bank.Ids(page), Is.EqualTo(new[] { "S1", "S2", "S3", "S4", "S5" }));
        Assert.That(References(page), Is.EqualTo(new[] { null, Reference, null, null, null }));
        Assert.That(ReadTransactions(bank), Is.EqualTo(new[] { "1", "2", "3" }));
    }

    [Test]
    public async Task An_undoing_carries_none_and_the_movement_it_undoes_still_carries_its_own()
    {
        var bank = await Booked();
        var before = await bank.OnePage();
        bank.Account.Undo(2);
        var reads = ReadTransactions(bank).Count;

        var after = await bank.OnePage(before.Position);
        Assert.That(after.Items.Single(), Is.TypeOf<Undoing>());
        Assert.That(ReadTransactions(bank), Has.Count.EqualTo(reads), "no transaction is read for an undoing");

        var again = await bank.Page();
        Assert.That(again.Items.Take(5), Is.EqualTo(before.Items));
        Assert.That(References(again), Is.EqualTo(new[] { null, Reference, null, null, null, null }));
    }

    [Test]
    public async Task With_Fineract_gone_before_the_second_read_of_a_transaction_no_page_is_given()
    {
        var bank = await Booked();
        bank.StandIn.Before(Bank.IsTransaction, bank.StandIn.GoAway, nth: 2);

        Assert.That(await bank.Unreachable(), Does.Contain("GET /savingsaccounts/1/transactions/2").And.Contain("no answer"));
    }

    [TestCase(404, "{\"userMessageGlobalisationCode\":\"error.msg.resource.not.found\"}")]
    [TestCase(200, "[]")]
    [TestCase(200, "{\"id\":7}")]
    public async Task A_transaction_that_is_refused_or_is_another_one_is_unreachable(int status, string body)
    {
        var bank = await Booked();
        bank.StandIn.AnswerNextWith(status, body, Bank.IsTransaction);

        Assert.That(await bank.Unreachable(), Does.Contain("GET /savingsaccounts/1/transactions/1").And.Contain(status.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>A deposit of the test's, a debit the adapter booked, a deposit with a check's external id, interest and tax.</summary>
    private async Task<Bank> Booked()
    {
        var bank = await OpenBank();
        bank.Account.Deposit(1000m);
        var answer = await bank.Backend.Book(
            BookingRequest.Of(AccountNumber.Of(Number), Direction.Debit, Money.Of(600m, Currency.FromCode("NZD")), BookingReference.Of(Reference)), CancellationToken.None);
        Assert.That(answer, Is.EqualTo(new BookingAnswer.Booked()));
        bank.Account.Deposit(5m, externalId: "CHK-T-1a2b3c4d");
        bank.Account.PostInterest(2m, Today);
        bank.Account.WithholdTax(1m, Today);
        return bank;
    }

    private static List<string?> References(ActivityPage page) => [.. page.Items.Select(item => (item as Movement)?.BookingReference?.Text)];

    private static List<string> ReadTransactions(Bank bank) => [.. bank.StandIn.Requests.Where(Bank.IsTransaction).Select(request => request.Path.Split('/')[^1])];
}
