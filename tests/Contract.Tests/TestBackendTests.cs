using System.Net;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH3 R30, CH4 R52 and CH10 R9: the test backend does what its table says, seen through the feed. What /health shows of it is in
/// <see cref="BankUnderTestTests"/>, and the feed while the backend is away in <see cref="StatementFeedWithoutThemTests"/>.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class TestBackendTests(string backend)
{
    [Test]
    public async Task A_credit_and_a_debit_are_two_entries_and_the_balance_it_tells_is_the_statement_balance()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();

        await account.Credit(12.34m);
        await account.Debit(2.3m);
        var consumer = await StatementFeedTests.PulledToTheEnd(bank, account, entries: 2);

        Assert.That(consumer.Entries.Select(entry => entry.Signed), Is.EqualTo(new[] { 12.34m, -2.30m }));
        Assert.That(ConsumerPage.Number(consumer.LastPage!.Balance), Is.EqualTo(await account.Balance()));
    }

    [Test]
    public async Task While_the_balance_differs_nothing_more_is_served_and_when_it_is_put_right_it_is()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();
        await account.DifferBy(-1m);
        await account.Credit(10m);
        var consumer = bank.Consumer(account.Number);
        await consumer.PullUntil(got => got.Kind == "feedStopped");
        Assert.That(consumer.Entries, Is.Empty);

        await account.PutRight();

        await consumer.PullUntil(_ => consumer.Entries.Count == 1);
    }

    [Test]
    public async Task It_counts_the_movements_that_the_bank_asked_for()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await PaymentInstructionTests.Funded(bank);
        Assert.That(await account.MovementsAskedFor(), Is.Zero);
        var instruction = PaymentInstructionTests.Instruction();

        Assert.That((await consumer.Send(instruction)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));

        await consumer.Send(instruction);
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
    }

    [Test]
    public async Task An_account_it_blocked_is_debited_again_once_the_block_is_off_and_one_it_closed_never()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await PaymentInstructionTests.Funded(bank);

        await account.Block(BlockedBookings.Both);
        Assert.That(await Sent(consumer), Is.EqualTo("AC06"));
        await account.Block(BlockedBookings.Credits);
        Assert.That(await Sent(consumer), Is.EqualTo("accepted"));
        await account.Block(BlockedBookings.Debits);
        Assert.That(await Sent(consumer), Is.EqualTo("AC06"));
        await account.Unblock();
        Assert.That(await Sent(consumer), Is.EqualTo("accepted"));
        await account.Close();
        Assert.That(await Sent(consumer), Is.EqualTo("AC04"));

        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(2));
    }

    /// <summary>The answer to a new instruction for a small amount: accepted, or the reason of its rejection.</summary>
    private static async Task<string?> Sent(ReferenceConsumer consumer)
    {
        var sent = await consumer.Send(PaymentInstructionTests.Instruction(amount: "1.00"));
        return sent.Answer?.RejectionReason ?? sent.Answer?.Answer ?? sent.Kind;
    }

    /// <summary>It has a bank of its own: a backend makes interest in its own way, which may end a business date.</summary>
    [Test]
    public async Task The_interest_and_the_tax_that_it_tells_are_what_it_booked()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var account = await bank.ServedAccount();
        await account.Credit(1000m);

        var paid = await account.PayInterest();
        var consumer = await StatementFeedTests.PulledToTheEnd(bank, account, entries: 3);

        Assert.That(paid.Interest, Is.GreaterThan(0m));
        Assert.That(paid.Tax, Is.GreaterThan(0m));
        Assert.That(consumer.Entries.Select(entry => entry.Signed), Is.EqualTo(new[] { 1000m, paid.Interest, -paid.Tax }));
        Assert.That(await account.Balance(), Is.EqualTo(1000m + paid.Interest - paid.Tax));
    }

    [Test]
    public async Task While_it_takes_no_booking_an_instruction_has_no_answer_and_afterwards_it_has_one()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await PaymentInstructionTests.Funded(bank);
        var instruction = PaymentInstructionTests.Instruction();

        await bank.Backend.StopTakingBookings();
        var sent = await consumer.Send(instruction);
        Assert.That((sent.Status, sent.Kind), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")));
        Assert.That(await account.MovementsAskedFor(), Is.Zero);

        await bank.Backend.TakeBookingsAgain();
        Assert.That((await consumer.SendUntilAnswered(instruction)).Answer?.Answer, Is.EqualTo("accepted"));
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
    }

    [Test]
    public async Task With_its_hook_a_booking_is_made_and_its_answer_is_lost()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await PaymentInstructionTests.Funded(bank);
        await bank.StopWorker();
        await bank.Backend.LoseTheNextAnswer();

        var sent = await consumer.Send(PaymentInstructionTests.Instruction());

        Assert.That((sent.Status, sent.Kind), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")));
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
    }
}
