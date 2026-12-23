using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Customers;
using MyBank.Channels.Store;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH3 R8 and R10: giving an account to a corporate customer.</summary>
public class AccountGivingTests
{
    [Test]
    public async Task A_feed_that_is_given_to_nobody_is_given_with_the_operator_and_the_time()
    {
        var database = await TestRun.SharedDatabase();
        var customer = await MadeCustomer(database.Channels);
        var (account, feedId) = await StartedFeed(database.Channels);

        var outcome = await Give(database.Channels, customer, account);

        Assert.That(outcome, Is.EqualTo(GiveAccountOutcome.Given));
        var row = await Given(database.Channels, feedId);
        Assert.That(row, Is.Not.Null);
        Assert.That(row!.CorporateCustomerId, Is.EqualTo(customer));
        Assert.That(row.GivenBy, Is.EqualTo("ana"));
        Assert.That(row.GivenAt, Is.EqualTo(Now));
    }

    [Test]
    public async Task The_same_again_is_already_given_and_the_row_is_as_it_was()
    {
        var database = await TestRun.SharedDatabase();
        var customer = await MadeCustomer(database.Channels);
        var (account, feedId) = await StartedFeed(database.Channels);
        await Give(database.Channels, customer, account);

        var outcome = await Give(database.Channels, customer, account, "ben", Now.AddHours(1));

        Assert.That(outcome, Is.EqualTo(GiveAccountOutcome.AlreadyGiven));
        var row = await Given(database.Channels, feedId);
        Assert.That(row!.GivenBy, Is.EqualTo("ana"));
        Assert.That(row.GivenAt, Is.EqualTo(Now));
    }

    [Test]
    public async Task For_another_corporate_customer_it_is_given_to_another_and_the_row_is_as_it_was()
    {
        var database = await TestRun.SharedDatabase();
        var customer = await MadeCustomer(database.Channels);
        var other = await MadeCustomer(database.Channels);
        var (account, feedId) = await StartedFeed(database.Channels);
        await Give(database.Channels, customer, account);

        var outcome = await Give(database.Channels, other, account);

        Assert.That(outcome, Is.EqualTo(GiveAccountOutcome.GivenToAnother));
        Assert.That((await Given(database.Channels, feedId))!.CorporateCustomerId, Is.EqualTo(customer));
    }

    [Test]
    public async Task An_account_with_no_feed_is_no_feed_and_an_unknown_corporate_customer_comes_before_it()
    {
        var database = await TestRun.SharedDatabase();
        var customer = await MadeCustomer(database.Channels);
        var (account, feedId) = await StartedFeed(database.Channels);

        Assert.That(await Give(database.Channels, customer, Account()), Is.EqualTo(GiveAccountOutcome.NoFeed));
        Assert.That(await Give(database.Channels, CustomerId(), account), Is.EqualTo(GiveAccountOutcome.UnknownCorporateCustomer));
        Assert.That(await Give(database.Channels, CustomerId(), Account()), Is.EqualTo(GiveAccountOutcome.UnknownCorporateCustomer));
        Assert.That(await Given(database.Channels, feedId), Is.Null);
    }

    [Test]
    public async Task An_unknown_corporate_customer_comes_before_given_to_another()
    {
        var database = await TestRun.SharedDatabase();
        var customer = await MadeCustomer(database.Channels);
        var (account, _) = await StartedFeed(database.Channels);
        await Give(database.Channels, customer, account);

        Assert.That(await Give(database.Channels, CustomerId(), account), Is.EqualTo(GiveAccountOutcome.UnknownCorporateCustomer));
    }

    [Test]
    public async Task Of_two_corporate_customers_at_once_one_is_given_the_account()
    {
        var database = await TestRun.SharedDatabase();
        for (var round = 0; round < 10; round++)
        {
            string[] customers = [await MadeCustomer(database.Channels), await MadeCustomer(database.Channels)];
            var (account, feedId) = await StartedFeed(database.Channels);

            var outcomes = await Task.WhenAll(customers.Select(customer => Task.Run(() => Give(database.Channels, customer, account))));

            Assert.That(outcomes, Is.EquivalentTo(new[] { GiveAccountOutcome.Given, GiveAccountOutcome.GivenToAnother }));
            Assert.That((await Given(database.Channels, feedId))!.CorporateCustomerId, Is.EqualTo(customers[Array.IndexOf(outcomes, GiveAccountOutcome.Given)]));
        }
    }

    [Test]
    public async Task One_corporate_customer_is_given_two_accounts_in_two_currencies()
    {
        var database = await TestRun.SharedDatabase();
        var customer = await MadeCustomer(database.Channels);
        var (inNzd, first) = await StartedFeed(database.Channels);
        var (inUsd, second) = await StartedFeed(database.Channels, "USD");

        Assert.That(await Give(database.Channels, customer, inNzd), Is.EqualTo(GiveAccountOutcome.Given));
        Assert.That(await Give(database.Channels, customer, inUsd), Is.EqualTo(GiveAccountOutcome.Given));

        Assert.That((await Given(database.Channels, first))!.CorporateCustomerId, Is.EqualTo(customer));
        Assert.That((await Given(database.Channels, second))!.CorporateCustomerId, Is.EqualTo(customer));
    }

    [Test]
    public async Task Text_outside_its_form_is_refused_and_no_row_is_written()
    {
        var database = await TestRun.SharedDatabase();
        var customer = await MadeCustomer(database.Channels);
        var (account, feedId) = await StartedFeed(database.Channels);

        Assert.That(await Give(database.Channels, "Harbour", account), Is.EqualTo(GiveAccountOutcome.NotACorporateCustomerId));
        Assert.That(await Give(database.Channels, customer, account.Replace("-", "", StringComparison.Ordinal)), Is.EqualTo(GiveAccountOutcome.NotAnAccountNumber));
        Assert.That(await Given(database.Channels, feedId), Is.Null);
    }

    [Test]
    public async Task An_account_is_given_while_a_run_of_intake_holds_its_feed()
    {
        var database = await TestRun.SharedDatabase();
        var customer = await MadeCustomer(database.Channels);
        var (account, feedId) = await StartedFeed(database.Channels);
        await using var connection = new SqlConnection(database.Channels);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = new SqlCommand($"SELECT FeedId FROM channels.Feed WITH (UPDLOCK) WHERE FeedId = {feedId}", connection, transaction);
        await command.ExecuteScalarAsync();

        Assert.That(await Give(database.Channels, customer, account), Is.EqualTo(GiveAccountOutcome.Given));
    }

    [Test]
    public async Task An_account_is_given_while_another_account_is_being_given()
    {
        await using var database = await TestRun.FreshDatabase();
        var customer = await MadeCustomer(database.Channels);
        var (another, _) = await StartedFeed(database.Channels);
        var (account, _) = await StartedFeed(database.Channels);
        await Give(database.Channels, customer, another);
        await using var connection = new SqlConnection(database.Channels);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM channels.CorporateCustomerAccount WITH (UPDLOCK, HOLDLOCK, INDEX (PK_CorporateCustomerAccount)) WHERE GivingId = 1", connection, transaction);
        Assert.That(await command.ExecuteScalarAsync(), Is.EqualTo(1));
        var giving = new AccountGiving(ChannelsStore.Contexts(database.Channels, lockTimeout: TimeSpan.FromMilliseconds(200)), new FakeTimeProvider(Now));

        Assert.That(await giving.Give(customer, account, "ana", CancellationToken.None), Is.EqualTo(GiveAccountOutcome.Given));
    }

    [Test]
    public async Task An_account_whose_only_feed_is_withdrawn_cannot_be_given_and_the_feed_that_replaces_it_can()
    {
        var database = await TestRun.SharedDatabase();
        var customer = await MadeCustomer(database.Channels);
        var (account, first) = await StartedFeed(database.Channels, "USD");
        await Give(database.Channels, customer, account);
        await Withdrawn(database.Channels, account);
        Assert.That(await Give(database.Channels, customer, account), Is.EqualTo(GiveAccountOutcome.NoFeed));

        var second = await StartedAgain(database.Channels, account);
        Assert.That(await Give(database.Channels, customer, account), Is.EqualTo(GiveAccountOutcome.Given));

        Assert.That((await Given(database.Channels, first))!.GivingId, Is.Not.EqualTo((await Given(database.Channels, second))!.GivingId));
    }

    private static Task<GiveAccountOutcome> Give(string connectionString, string customer, string account, string operatorName = "ana", DateTimeOffset? at = null) =>
        new AccountGiving(Contexts(connectionString), new FakeTimeProvider(at ?? Now)).Give(customer, account, operatorName, CancellationToken.None);
}
