using static MyBank.Contract.Tests.PaymentInstructionTests;
using static MyBank.Contract.Tests.PaymentInstructionWithoutThemTests;
using static MyBank.Contract.Tests.ReturnInstructionTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH6 R16 to R18 and R24 to R27, as a client sees them: an inward payment that goes back while the backend takes no booking or the hosts are stopped. Each
/// test has a bank under test of its own. An answer that is lost is in <see cref="AnswerLostTests"/>.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class ReturnInstructionWithoutThemTests(string backend)
{
    [Test]
    public async Task While_the_backend_takes_no_booking_a_return_instruction_is_not_answered_and_afterwards_it_is()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer, credit, _) = await WithAnInwardPayment(bank);
        await bank.Backend.StopTakingBookings();
        var instruction = Return(credit);

        AssertUnavailable(await consumer.Send(instruction));
        Assert.That((await consumer.Pull()).Page!.Entries, Is.Empty, "the feed is served meanwhile");
        AssertUnavailable(await consumer.Send(instruction));

        await bank.Backend.TakeBookingsAgain();
        await AssertAccepted(consumer, instruction);
        await AssertOneDebit(account, consumer, credit, "MS02", instruction.InstructionId);
    }

    [Test]
    public async Task A_return_instruction_that_is_not_sent_again_is_completed_all_the_same()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer, credit, _) = await WithAnInwardPayment(bank);
        await bank.Backend.StopTakingBookings();
        var instruction = Return(credit);
        AssertUnavailable(await consumer.Send(instruction));

        await bank.Backend.TakeBookingsAgain();

        await AssertOneDebit(account, consumer, credit, "MS02", instruction.InstructionId);
    }

    [Test]
    public async Task While_a_recall_has_no_outcome_a_return_instruction_has_no_answer_and_the_payment_goes_back_once()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer, credit, inwardPaymentId) = await WithAnInwardPayment(bank);
        await bank.Backend.StopTakingBookings();
        var (request, instruction) = (Guid.NewGuid().ToString("N"), Return(credit));
        Assert.That(await bank.Recall(inwardPaymentId, request), Is.EqualTo("unavailable"));
        AssertUnavailable(await consumer.Send(instruction));

        await bank.Backend.TakeBookingsAgain();
        await consumer.PullUntil(_ => consumer.WentBack.Count == 1);

        var sent = await consumer.SendUntilAnswered(instruction);
        Assert.That((sent.Answer?.Answer, sent.Answer?.RejectionReason), Is.EqualTo(("rejected", "FF12")), sent.ToString());
        Assert.That(await bank.Recall(inwardPaymentId, request), Is.EqualTo("recalled"));
        await AssertOneDebit(account, consumer, credit, "FOCR", endToEndId: null);
    }

    [Test]
    public async Task After_both_hosts_stop_and_start_the_same_return_instruction_gets_the_same_answer()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer, credit, _) = await WithAnInwardPayment(bank);
        var instruction = Return(credit);
        var first = await Accepted(consumer, instruction);

        await Task.WhenAll(bank.StopApi(), bank.StopWorker());
        await bank.StartHosts();

        Assert.That(await Accepted(consumer, instruction), Is.EqualTo(first));
        await AssertOneDebit(account, consumer, credit, "MS02", instruction.InstructionId);
        await consumer.AskAgainForAll();
    }

    internal static async Task<(ITestAccount Account, ReferenceConsumer Consumer, ConsumerEntry Credit, string InwardPaymentId)> WithAnInwardPayment(BankUnderTest bank)
    {
        var (account, consumer) = await Funded(bank);
        var (credit, inwardPaymentId) = await Arrived(bank, account, consumer);
        return (account, consumer, credit, inwardPaymentId);
    }

    internal static async Task AssertAccepted(ReferenceConsumer consumer, ConsumerReturnInstruction instruction)
    {
        var sent = await consumer.SendUntilAnswered(instruction);
        Assert.That(sent.Answer?.Answer, Is.EqualTo("accepted"), sent.ToString());
    }

    /// <summary>The backend holds the credit and one debit that the bank asked for, and the feed gives one entry for each.</summary>
    internal static async Task AssertOneDebit(ITestAccount account, ReferenceConsumer consumer, ConsumerEntry credit, string reason, string? endToEndId)
    {
        await consumer.PullUntil(_ => consumer.WentBack.Count == 1);
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(2));
        Assert.That(consumer.Entries, Has.Count.EqualTo(3));
        AssertWentBack(consumer.Entries[2], credit, reason, endToEndId);
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("1000.00"));
    }
}
