using static MyBank.Contract.Tests.EndOfDayStatementTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH3 R4 and CH8 R15: a movement that counts from a date after the business date. It runs for the backends that take one (MG1 R30). It has a bank under test
/// of its own, whose business date it moves on.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.ThatTakeALaterValueDate))]
public sealed class LaterValueDateTests(string backend)
{
    [Test]
    public async Task It_is_an_entry_with_that_value_date_in_the_statement_of_the_date_on_which_it_was_booked()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var today = await bank.Backend.BusinessDate();
        var account = await bank.ServedAccount();
        await account.Credit(100m);
        await account.Credit(0.01m, today.AddDays(1));
        var consumer = await StatementFeedTests.PulledToTheEnd(bank, account, entries: 2);
        Assert.That((consumer.Entries[1].BookingDate, consumer.Entries[1].ValueDate), Is.EqualTo((Text(today), Text(today.AddDays(1)))));

        var statement = await StatementOf(consumer, await EndTheDate(bank));

        Assert.That(statement.Entries.Select(stated => stated.Entry), Is.EqualTo(consumer.Entries));
        Assert.That(statement.Closing.Signed, Is.EqualTo(100.01m));
    }
}
