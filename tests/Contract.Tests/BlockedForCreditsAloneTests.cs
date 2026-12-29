namespace MyBank.Contract.Tests;

/// <summary>CH10 R4 and R9: an account that is blocked for credits alone. It runs for the backends that have that state (MG1 R30).</summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.ThatBlockCreditsAlone))]
public sealed class BlockedForCreditsAloneTests(string backend)
{
    [Test]
    public async Task It_is_debited_all_the_same()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await PaymentInstructionTests.Funded(bank);

        await account.Block(BlockedBookings.Credits);

        Assert.That(await TestBackendTests.Sent(consumer), Is.EqualTo("accepted"));
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
    }
}
