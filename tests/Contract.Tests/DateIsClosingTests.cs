using static MyBank.Contract.Tests.EndOfDayStatementTests;
using static MyBank.Contract.Tests.PaymentInstructionTests;
using static MyBank.Contract.Tests.PaymentInstructionWithoutThemTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// MG1 R32, with ADR 0003 points 33 to 35: the bank while the business date of its backend is closing. It runs for the backends that have that state (MG1 R30).
/// It has a bank under test of its own.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.ThatCloseADate))]
public sealed class DateIsClosingTests(string backend)
{
    [Test]
    public async Task A_payment_instruction_has_no_answer_until_the_date_has_closed_and_its_one_debit_is_of_the_next_date()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer) = await Funded(bank);
        var today = await bank.Backend.BusinessDate();
        var instruction = Instruction();

        await bank.Backend.StopTakingBookings();
        AssertUnavailable(await consumer.Send(instruction));

        // Every read is answered: the feed is checked again, both hosts have their backend, and the business date is still the one that is closing.
        var before = (await consumer.Pull()).Page!.CheckedDateTime;
        await consumer.PullUntil(got => string.CompareOrdinal(got.Page?.CheckedDateTime, before) > 0);
        await BankUnderTest.WaitForHealth(bank.Api, "channels:backend", "healthy");
        await BankUnderTest.WaitForHealth(bank.Worker, "channels:backend", "healthy");
        Assert.That(await bank.Backend.BusinessDate(), Is.EqualTo(today));
        AssertNotMade(await consumer.AskStatement(Text(today)), "statementNotReady");
        AssertUnavailable(await consumer.Send(instruction));

        await bank.Backend.TakeBookingsAgain();
        var sent = await consumer.SendUntilAnswered(instruction);
        Assert.That(sent.Answer?.Answer, Is.EqualTo("accepted"), sent.ToString());
        await AssertOneDebit(account, consumer);
        Assert.That(consumer.Entries.Select(entry => entry.BookingDate), Is.EqualTo(new[] { Text(today), Text(today.AddDays(1)) }));
        Assert.That((await StatementOf(consumer, Text(today))).Entries.Select(stated => stated.Entry), Is.EqualTo(consumer.Entries.Take(1)));
    }
}
