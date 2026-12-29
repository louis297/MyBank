using static MyBank.Contract.Tests.PaymentInstructionTests;
using static MyBank.Contract.Tests.PaymentInstructionWithoutThemTests;
using static MyBank.Contract.Tests.ReturnInstructionTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH4 R20 to R24, CH5 R16 to R18 and CH6 R16 to R18: a booking that the backend made and whose answer was lost, which the bank finds again by its booking
/// reference. It runs for the backends that have that state (MG1 R30). Each test has a bank under test of its own.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.ThatLoseAnAnswer))]
public sealed class AnswerLostTests(string backend)
{
    [Test]
    public async Task With_its_hook_a_booking_is_made_and_its_answer_is_lost()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        await bank.StopWorker();
        await bank.Backend.LoseTheNextAnswer();

        AssertUnavailable(await consumer.Send(Instruction()));

        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
    }

    [Test]
    public async Task A_payment_instruction_that_is_sent_again_is_answered_and_there_is_one_debit()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        await bank.Backend.LoseTheNextAnswer();
        var instruction = Instruction();

        AssertUnavailable(await consumer.Send(instruction));

        var sent = await consumer.SendUntilAnswered(instruction);
        Assert.That(sent.Answer?.Answer, Is.EqualTo("accepted"), sent.ToString());
        await AssertOneDebit(account, consumer);
    }

    [Test]
    public async Task A_return_instruction_that_is_sent_again_is_answered_and_there_is_one_debit()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer, credit, _) = await ReturnInstructionWithoutThemTests.WithAnInwardPayment(bank);
        await bank.Backend.LoseTheNextAnswer();
        var instruction = Return(credit);

        AssertUnavailable(await consumer.Send(instruction));

        await ReturnInstructionWithoutThemTests.AssertAccepted(consumer, instruction);
        await ReturnInstructionWithoutThemTests.AssertOneDebit(account, consumer, credit, "MS02", instruction.InstructionId);
    }

    [Test]
    public async Task A_credit_of_a_window_is_asked_for_again_and_there_is_one_credit()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        await bank.Inject(account);
        await bank.Backend.LoseTheNextAnswer();

        // The bank waits 30 seconds for the answer that was lost (CH9 R9), and only then asks again.
        await bank.SettleAWindow(within: TimeSpan.FromSeconds(75));

        await SimulatedClearingWithoutThemTests.AssertOneCredit(account, consumer);
    }
}
