using System.Text.Json;
using static MyBank.Contract.Tests.PaymentInstructionTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH5 R16 to R18, as an operator and a client see them: a settlement window while the backend is away, an answer is lost or
/// the hosts are stopped. Each test has a bank under test of its own.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class SimulatedClearingWithoutThemTests(string backend)
{
    [Test]
    public async Task While_the_backend_is_away_a_window_is_settling_and_afterwards_it_is_settled()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        await bank.Inject(account);
        await bank.Backend.GoAway();

        var number = await bank.AskForWindow();
        await bank.WindowOnceItIs("settling", number);
        for (var n = 0; n < 5; n++)
        {
            var window = await bank.ReadWindow(number);
            Assert.That((window.GetProperty("state").GetString(), Count(window, "bookings"), Count(window, "bookingsNotBooked")), Is.EqualTo(("settling", 1, 1)));
            Assert.That((await consumer.Pull()).Page!.Entries, Is.Empty, "the feed is served meanwhile");
            await Task.Delay(500);
        }

        await bank.Backend.ComeBack();
        Assert.That(Count(await bank.WindowOnceItIs("settled", number), "bookingsNotBooked"), Is.Zero);
        await AssertOneCredit(account, consumer);
    }

    [Test]
    public async Task An_answer_that_was_lost_is_asked_for_again_and_there_is_one_credit()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        await bank.Inject(account);
        await bank.Backend.LoseTheNextAnswer();

        // The bank waits 30 seconds for the answer that was lost (CH9 R9), and only then asks again.
        await bank.SettleAWindow(within: TimeSpan.FromSeconds(75));

        await AssertOneCredit(account, consumer);
    }

    [Test]
    public async Task After_both_hosts_stop_and_start_the_window_is_settled_and_there_is_one_credit()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        await bank.Inject(account);
        var number = await bank.AskForWindow();

        await Task.WhenAll(bank.StopApi(), bank.StopWorker());
        await bank.StartHosts();

        await bank.WindowOnceItIs("settled", number);
        await AssertOneCredit(account, consumer);
        await consumer.AskAgainForAll();
    }

    private static int Count(JsonElement window, string field) => window.GetProperty(field).GetInt32();

    /// <summary>The backend holds one movement that the bank asked for, and the feed gives one entry for it.</summary>
    private static async Task AssertOneCredit(ITestAccount account, ReferenceConsumer consumer)
    {
        await consumer.PullUntil(_ => consumer.Entries.Count >= 2);
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
        Assert.That(consumer.Entries, Has.Count.EqualTo(2));
        SimulatedClearingTests.AssertInward(consumer.Entries[1]);
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("1250.00"));
    }
}
