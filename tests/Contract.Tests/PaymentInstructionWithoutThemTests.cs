using System.Net;
using static MyBank.Contract.Tests.PaymentInstructionTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH4 R20 to R24, as a client sees them: a payment instruction while an answer is lost, the backend is away or the hosts
/// are stopped. Each test has a bank under test of its own.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class PaymentInstructionWithoutThemTests(string backend)
{
    [Test]
    public async Task An_answer_that_was_lost_is_given_when_the_instruction_is_sent_again_and_there_is_one_debit()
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
    public async Task While_the_backend_is_away_an_instruction_is_not_answered_and_afterwards_it_is()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        await bank.Backend.GoAway();
        var instruction = Instruction();

        AssertUnavailable(await consumer.Send(instruction));
        Assert.That((await consumer.Pull()).Page!.Entries, Is.Empty, "the feed is served meanwhile");
        AssertUnavailable(await consumer.Send(instruction));

        await bank.Backend.ComeBack();
        var sent = await consumer.SendUntilAnswered(instruction);
        Assert.That(sent.Answer?.Answer, Is.EqualTo("accepted"), sent.ToString());
        await AssertOneDebit(account, consumer);
    }

    [Test]
    public async Task An_instruction_that_is_not_sent_again_is_completed_all_the_same()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        await bank.Backend.GoAway();
        var instruction = Instruction();
        AssertUnavailable(await consumer.Send(instruction));

        await bank.Backend.ComeBack();
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);

        Assert.That(consumer.Entries[1].EndToEndId, Is.EqualTo(instruction.InstructionId));
        var sent = await consumer.SendUntilAnswered(instruction);
        Assert.That(sent.Answer?.Answer, Is.EqualTo("accepted"), sent.ToString());
        await AssertOneDebit(account, consumer);
    }

    [Test]
    public async Task After_both_hosts_stop_and_start_the_same_instruction_gets_the_same_answer()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        var instruction = Instruction();
        var first = await Accepted(consumer, instruction);

        await Task.WhenAll(bank.StopApi(), bank.StopWorker());
        await bank.StartHosts();

        Assert.That(await Accepted(consumer, instruction), Is.EqualTo(first));
        await AssertOneDebit(account, consumer);
        await consumer.AskAgainForAll();
    }

    private static void AssertUnavailable(Sent sent) =>
        Assert.That((sent.Status, sent.Kind), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")), sent.ToString());

    /// <summary>The backend holds one movement that the bank asked for, and the feed gives one entry for it.</summary>
    private static async Task AssertOneDebit(ITestAccount account, ReferenceConsumer consumer)
    {
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
        Assert.That(consumer.Entries, Has.Count.EqualTo(2));
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("400.00"));
    }
}
