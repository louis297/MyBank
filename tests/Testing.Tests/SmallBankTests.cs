using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>MG3 R33 and R34: the small bank, taken on by the fixture, is what the rule says that it is, and passes the checks of the books.</summary>
public sealed class SmallBankTests
{
    private static readonly FirstBusinessDate First = new(BusinessDate.Of(2026, 12, 6), CalendarMode.FastForward, TimeProvider.System);

    [Test]
    public async Task It_passes_every_check_of_the_books_when_it_is_taken_on_and_after_its_first_close()
    {
        await using var database = await TestRun.FreshDatabase(first: First, currencies: [.. SmallBank.Currencies]);
        var bank = await SmallBank.Prepare(database);

        await bank.TakeOn(database);

        await EveryCheckPasses(database);
        foreach (var currency in SmallBank.Currencies)
        {
            Assert.That(
                await Sql.Scalar(
                    database.Core,
                    "SELECT SUM(IIF(line.Side = N'debit', line.Amount, -line.Amount)) FROM core.PostingLine AS line INNER JOIN core.GlAccount AS its ON its.GlAccountId = line.GlAccountId " +
                    $"WHERE its.GlAccountNumber = N'{TakingOnFixtures.MigrationTransit(currency)}'"),
                Is.Zero, currency.Code);
        }

        await database.MoveTheBusinessDateOn(1);
        await EveryCheckPasses(database);
    }

    /// <summary>What another caller has taken on is not taken on again, and changes nothing.</summary>
    [Test]
    public async Task It_can_be_taken_on_twice()
    {
        await using var database = await TestRun.FreshDatabase(first: First, currencies: [.. SmallBank.Currencies]);
        var bank = await SmallBank.Prepare(database);
        await bank.TakeOn(database);
        const string Postings = "SELECT COUNT(*) FROM core.Posting";
        var before = await Sql.Scalar(database.Core, Postings);

        await bank.TakeOn(database, inPagesOf: 3);

        Assert.That(await Sql.Scalar(database.Core, Postings), Is.EqualTo(before));
        await EveryCheckPasses(database);
    }

    private static async Task EveryCheckPasses(TestDatabase database)
    {
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
        Assert.That(await ProductBooks.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
    }
}
