using static MyBank.Contract.Tests.PaymentInstructionTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH5 R2 to R7: money that arrives, and a payment that comes back, as a client sees them, once for each backend. Each test
/// has accounts of its own, and sends and pulls with the reference consumer, which holds every entry to R36. A window takes
/// what every test of the bank has waiting, so a test of what comes before a window has a bank of its own.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class SimulatedClearingTests(string backend)
{
    [Test]
    public async Task An_inward_payment_is_a_credit_entry_that_says_who_paid()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);

        await bank.Inject(account);
        await bank.SettleAWindow();
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);

        AssertInward(consumer.Entries[1]);
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("1250.00"));
        Assert.That(await account.Balance(), Is.EqualTo(1250m));
        await consumer.AskAgainForAll();
    }

    [Test]
    public async Task Nothing_arrives_before_a_window()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        await bank.Inject(account);

        for (var n = 0; n < 10; n++)
        {
            Assert.That((await consumer.Pull()).Page!.Entries, Is.Empty);
            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        await bank.AskForWindow();
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);
        AssertInward(consumer.Entries[1]);
    }

    [Test]
    public async Task The_same_injection_ten_times_is_one_credit()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var request = Guid.NewGuid().ToString("N");
        var first = await bank.Inject(account, requestId: request);

        for (var n = 0; n < 9; n++)
        {
            Assert.That(await bank.Inject(account, requestId: request), Is.EqualTo(first));
        }

        await bank.SettleAWindow();
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
        await AssertEntries(2, bank, account, consumer);
    }

    [Test]
    public async Task A_name_with_a_macron_comes_back_code_point_for_code_point()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);

        await bank.Inject(account, payer: "Te Whānau Trading Company");
        await bank.AskForWindow();
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);

        Assert.That(consumer.Entries[1].Counterparty, Is.EqualTo(new ConsumerCounterparty("Te Whānau Trading Company", BankUnderTest.PayerAccount)));
    }

    [Test]
    public async Task A_payment_that_comes_back_is_a_credit_entry_that_returns_its_debit_and_says_why()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var instruction = Instruction();
        var answer = await Accepted(consumer, instruction);
        await bank.SettleAWindow();
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);

        Assert.That(await bank.ComesBack(answer.PaymentId), Is.EqualTo("recorded"));
        await bank.SettleAWindow();
        await consumer.PullUntil(_ => consumer.Entries.Count == 3);

        var (debit, back) = (consumer.Entries[1], consumer.Entries[2]);
        Assert.That(
            (back.Direction, back.Amount, back.ReturnOf, back.ReturnReason, back.EndToEndId, back.Counterparty, back.Reference, back.Kind),
            Is.EqualTo(("CRDT", "600.00", debit.EntryId, "AC04", instruction.InstructionId, instruction.Payee, "Order 88", "ordinary")));
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("1000.00"));
        Assert.That(await account.Balance(), Is.EqualTo(1000m));
        Assert.That(consumer.CameBack, Is.EquivalentTo(new Dictionary<string, string> { [instruction.InstructionId] = "AC04" }));

        // The answer stands, and the payment comes back once.
        Assert.That(await Accepted(consumer, instruction), Is.EqualTo(answer));
        Assert.That(await bank.ComesBack(answer.PaymentId, "MS03"), Is.EqualTo("alreadyReturned"));
        await bank.SettleAWindow();
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(2));
        await AssertEntries(3, bank, account, consumer);
        await consumer.AskAgainForAll();
    }

    [Test]
    public async Task A_payment_that_no_window_has_sent_cannot_come_back()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        var answer = await Accepted(consumer, Instruction());

        Assert.That(await bank.ComesBack(answer.PaymentId), Is.EqualTo("notSent accepted"));

        await bank.Inject(account);
        await bank.SettleAWindow();
        await consumer.PullUntil(_ => consumer.Entries.Count == 3);
        AssertInward(consumer.Entries[2]);
        Assert.That((await consumer.Pull()).Page!.Entries, Is.Empty);
        Assert.That(consumer.CameBack, Is.Empty);
    }

    [Test]
    public async Task Money_that_arrived_can_be_paid_out()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();
        await account.Credit(100m);
        var consumer = bank.Consumer(account.Number);
        Assert.That((await consumer.Send(Instruction("300.00"))).Answer?.Answer, Is.EqualTo("rejected"));

        await bank.Inject(account);
        await bank.SettleAWindow();

        await Accepted(consumer, Instruction("300.00"));
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("50.00"));
    }

    [Test]
    public async Task Between_two_corporate_customers_of_the_bank_each_sees_its_own_side()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (_, payer) = await Funded(bank);
        var (account, payee) = await Funded(bank, customer: BankUnderTest.Second);
        var instruction = Instruction() with { Payee = new ConsumerCounterparty("Harbour Traders", account.Number) };

        await Accepted(payer, instruction);
        await bank.SettleAWindow();
        await bank.Inject(account, "600.00", payer: "First Ltd");
        await bank.SettleAWindow();

        await payer.PullUntil(_ => payer.AcceptedWithNoEntry.Count == 0);
        await payee.PullUntil(_ => payee.Entries.Count == 2);
        Assert.That((payer.Entries.Count, payer.Entries[1].Direction, payer.LastPage!.Balance), Is.EqualTo((2, "DBIT", "400.00")));
        Assert.That((payee.Entries[1].Direction, payee.Entries[1].Counterparty?.Name, payee.LastPage!.Balance), Is.EqualTo(("CRDT", "First Ltd", "1600.00")));
        Assert.That(payee.Entries[1].EndToEndId, Is.Null);
    }

    [Test]
    public async Task An_inward_payment_in_another_currency_is_an_entry_of_that_account_alone()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (_, ofNzd) = await Funded(bank);
        var (account, ofUsd) = await Funded(bank, "USD");

        await bank.Inject(account);
        await bank.SettleAWindow();
        await ofUsd.PullUntil(_ => ofUsd.Entries.Count == 2);

        Assert.That((ofUsd.Entries[1].Currency, ofUsd.LastPage!.Balance), Is.EqualTo(("USD", "1250.00")));
        Assert.That((await ofNzd.Pull()).Page!.Entries, Is.Empty);
    }

    [Test]
    public async Task A_stopped_feed_gives_the_entry_when_it_is_put_right()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        await account.DifferBy(0.01m);
        await consumer.PullUntil(got => got.Kind == "feedStopped");

        await bank.Inject(account);
        await bank.SettleAWindow();
        for (var n = 0; n < 3; n++)
        {
            Assert.That((await consumer.Pull()).Kind, Is.EqualTo("feedStopped"));
            await Task.Delay(500);
        }

        await account.PutRight();
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);
        AssertInward(consumer.Entries[1]);
    }

    /// <summary>The entry of the inward payment of the test list.</summary>
    internal static void AssertInward(ConsumerEntry entry) => Assert.That(
        (entry.Direction, entry.Amount, entry.Kind, entry.Counterparty, entry.Reference, entry.EndToEndId, entry.ReturnOf, entry.ReturnReason),
        Is.EqualTo(("CRDT", "250.00", "ordinary", new ConsumerCounterparty("Aroha Ngāta", BankUnderTest.PayerAccount), "INV 20417", (string?)null, (string?)null, (string?)null)));

    /// <summary>The feed has so many entries and no other: a credit that the backend books now is the very next one.</summary>
    private static async Task AssertEntries(int expected, BankUnderTest bank, ITestAccount account, ReferenceConsumer consumer)
    {
        await account.Credit(1m);
        await consumer.PullUntil(_ => consumer.Entries.Any(entry => entry.Amount == "1.00"));
        Assert.That(consumer.Entries, Has.Count.EqualTo(expected + 1), bank.Worker.Output);
    }
}
