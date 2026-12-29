using System.Net;
using static MyBank.Contract.Tests.PaymentInstructionTests;
using static MyBank.Contract.Tests.ReturnInstructionTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH10 R2 to R4 and R47: what the bank's books refuse, as a client sees it, once for each backend. Each test has accounts of its
/// own, and sends and pulls with the reference consumer, which refuses an entry of a rejected instruction. Every response passes
/// through the check of CH1 R27, and none has a word of the backend or of its port.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class RefusedBookingTests(string backend)
{
    [Test]
    public async Task Out_of_a_closed_account_an_instruction_is_rejected_for_good_and_its_feed_is_still_served()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Emptied(bank);
        await account.Close();
        var instruction = Instruction();

        var first = await Rejected(consumer, instruction, "AC04");

        Assert.That(first.PaymentId, Is.Not.Empty);
        for (var sent = 2; sent <= 10; sent++)
        {
            Assert.That(await Rejected(consumer, instruction, "AC04"), Is.EqualTo(first));
        }

        Assert.That(await account.MovementsAskedFor(), Is.Zero);
        var pulled = await consumer.Pull();
        Assert.That((pulled.Status, pulled.Page?.Entries.Count), Is.EqualTo((HttpStatusCode.OK, 0)), pulled.ToString());
        Assert.That(consumer.Entries, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task A_rejection_of_a_blocked_account_outlives_the_block_and_a_new_instruction_does_not_meet_it()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        await account.Block(BlockedBookings.Debits);
        var instruction = Instruction();
        var rejected = await Rejected(consumer, instruction, "AC06");

        await account.Unblock();

        Assert.That(await Rejected(consumer, instruction, "AC06"), Is.EqualTo(rejected));
        var again = instruction with { InstructionId = Guid.NewGuid().ToString("N") };
        await Accepted(consumer, again);
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        Assert.That((consumer.Entries[^1].Direction, consumer.Entries[^1].EndToEndId), Is.EqualTo(("DBIT", again.InstructionId)));
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
    }

    [Test]
    public async Task Out_of_an_account_that_the_books_do_not_have_an_instruction_is_rejected_and_the_feed_is_stopped()
    {
        const string account = "99-0009-0000001-000";
        var bank = await BankUnderTest.Shared(backend);
        await bank.StartFeed(account, "NZD");
        await bank.Give(account, BankUnderTest.First);
        var consumer = bank.Consumer(account);

        await Rejected(consumer, Instruction(), "AC01");

        var pulled = await consumer.PullUntil(got => got.Kind is not null);
        Assert.That((pulled.Status, pulled.Kind), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "feedStopped")), pulled.ToString());
    }

    [Test]
    public async Task An_account_whose_feed_was_started_in_another_currency_is_rejected_until_an_operator_has_put_it_right()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.Backend.NewAccount("USD");
        await account.Credit(1000m);
        await bank.StartFeed(account.Number, "NZD");
        await bank.Give(account, BankUnderTest.First);
        await Rejected(bank.Consumer(account.Number), Instruction(), "AM03");

        await bank.WithdrawFeed(account.Number);
        await bank.StartFeed(account);
        await bank.Give(account, BankUnderTest.First);

        // It never got an entry of the feed that was withdrawn, so it begins at the start.
        var consumer = bank.Consumer(account.Number);
        await consumer.PullUntil(_ => consumer.Entries.Count == 1);
        Assert.That((consumer.Entries[0].Amount, consumer.Entries[0].Currency), Is.EqualTo(("1000.00", "USD")));
        await Accepted(consumer, Instruction() with { Currency = "USD" });
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("400.00"));
    }

    [Test]
    public async Task A_return_instruction_out_of_a_blocked_account_is_rejected_and_a_later_one_sends_the_payment_back()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var (credit, _) = await Arrived(bank, account, consumer);
        await account.Block(BlockedBookings.Debits);
        await Rejected(consumer, Return(credit), "AC06");

        await account.Unblock();
        var second = Return(credit);
        await Accepted(consumer, second);
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);

        AssertWentBack(consumer.Entries[^1], credit, "MS02", second.InstructionId);
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(2), "the credit and one debit");
    }

    /// <summary>It has a bank of its own: a window of another test would book the payment before the account is closed.</summary>
    [Test]
    public async Task An_inward_payment_that_the_books_refuse_never_shows()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Emptied(bank);
        await bank.Inject(account);
        await account.Close();

        var window = await bank.WindowOnceItIs("settled", await bank.AskForWindow());

        Assert.That((window.GetProperty("bookings").GetInt32(), window.GetProperty("bookingsRefused").GetInt32()), Is.EqualTo((1, 1)));
        var (_, ofAnother) = await Funded(bank);
        await ofAnother.PullUntil(_ => ofAnother.Entries.Count == 1);
        var pulled = await consumer.Pull();
        Assert.That((pulled.Status, pulled.Page?.Entries.Count), Is.EqualTo((HttpStatusCode.OK, 0)), pulled.ToString());
        Assert.That(await account.MovementsAskedFor(), Is.Zero);
    }

    /// <summary>A served account out of which its money was taken, as a bank has it before it closes one, and its consumer, which has both entries.</summary>
    private static async Task<(ITestAccount Account, ReferenceConsumer Consumer)> Emptied(BankUnderTest bank)
    {
        var (account, consumer) = await Funded(bank);
        await account.Debit(1000m);
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);
        return (account, consumer);
    }

    private static async Task<ConsumerAnswer> Rejected(ReferenceConsumer consumer, ConsumerSending instruction, string reason)
    {
        var sent = await consumer.Send(instruction);
        Assert.That((sent.Status, sent.Answer?.Answer, sent.Answer?.RejectionReason), Is.EqualTo((HttpStatusCode.OK, "rejected", reason)), sent.ToString());
        return sent.Answer!;
    }
}
