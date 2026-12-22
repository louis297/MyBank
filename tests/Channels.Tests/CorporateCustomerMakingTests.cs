using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Customers;
using MyBank.Channels.Domain;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH3 R7 and R9: the corporate customer id, and making a corporate customer.</summary>
public class CorporateCustomerMakingTests
{
    [TestCase("harbour-traders")]
    [TestCase("a")]
    [TestCase("abcdefghijklmnopqrstuvwxyz-01234567")]
    public void Small_letters_digits_and_hyphens_make_an_id(string text)
    {
        Assert.That(CorporateCustomerId.TryOf(text, out var id), Is.True);
        Assert.That(id!.Text, Is.EqualTo(text));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("abcdefghijklmnopqrstuvwxyz-012345678")]
    [TestCase("Harbour")]
    [TestCase("harbour traders")]
    [TestCase("harbour_traders")]
    [TestCase("harbour.traders")]
    [TestCase("h\u0101rbour")]
    [TestCase("harbour\n")]
    public void Text_in_another_form_makes_none(string? text)
    {
        Assert.That(CorporateCustomerId.TryOf(text, out var id), Is.False);
        Assert.That(id, Is.Null);
    }

    [Test]
    public async Task For_a_new_id_the_corporate_customer_is_made_with_the_operator_and_the_time()
    {
        var database = await TestRun.SharedDatabase();
        var id = CustomerId();

        var outcome = await Making(database.Channels, new FakeTimeProvider(Now)).Make(id, "ana", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(MakeCorporateCustomerOutcome.Made));
        var row = await Customer(database.Channels, id);
        Assert.That(row, Is.Not.Null);
        Assert.That(row!.MadeBy, Is.EqualTo("ana"));
        Assert.That(row.MadeAt, Is.EqualTo(Now));
    }

    [Test]
    public async Task The_same_id_again_is_already_there_and_the_row_is_as_it_was()
    {
        var database = await TestRun.SharedDatabase();
        var id = CustomerId();
        var time = new FakeTimeProvider(Now);
        await Making(database.Channels, time).Make(id, "ana", CancellationToken.None);
        time.Advance(TimeSpan.FromHours(1));

        var outcome = await Making(database.Channels, time).Make(id, "ben", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(MakeCorporateCustomerOutcome.AlreadyThere));
        var row = await Customer(database.Channels, id);
        Assert.That(row!.MadeBy, Is.EqualTo("ana"));
        Assert.That(row.MadeAt, Is.EqualTo(Now));
    }

    [Test]
    public async Task Of_twenty_calls_at_once_for_one_id_one_makes_it_and_nineteen_are_repeats()
    {
        var database = await TestRun.SharedDatabase();
        var id = CustomerId();
        var making = Making(database.Channels, new FakeTimeProvider(Now));

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => making.Make(id, "ana", CancellationToken.None))));

        Assert.That(outcomes.Count(outcome => outcome == MakeCorporateCustomerOutcome.Made), Is.EqualTo(1));
        Assert.That(outcomes.Count(outcome => outcome == MakeCorporateCustomerOutcome.AlreadyThere), Is.EqualTo(19));
        Assert.That(await Customer(database.Channels, id), Is.Not.Null);
    }

    [Test]
    public async Task Text_that_is_no_id_is_refused_and_no_row_is_written()
    {
        var database = await TestRun.SharedDatabase();
        var id = "Harbour" + CustomerId();

        var outcome = await Making(database.Channels, new FakeTimeProvider(Now)).Make(id, "ana", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(MakeCorporateCustomerOutcome.NotACorporateCustomerId));
        Assert.That(await Customer(database.Channels, id), Is.Null);
    }

    private static CorporateCustomerMaking Making(string connectionString, TimeProvider time) => new(Contexts(connectionString), time);
}
