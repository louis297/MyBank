using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Customers;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH10 R28: ending a corporate customer's use of an account, and giving the account again. The account is given to the first of two.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class AccountWithdrawingTests
{
    private const string Reason = "Given to the wrong corporate customer";

    private readonly FakeTimeProvider _time = new(Now);
    private readonly ListLogger<AccountWithdrawing> _log = new();
    private string _store = string.Empty;
    private string _first = string.Empty;
    private string _second = string.Empty;
    private string _account = string.Empty;
    private int _feedId;

    [SetUp]
    public async Task GiveAnAccountToTheFirst()
    {
        _store = (await TestRun.SharedDatabase()).Channels;
        (_first, _second) = (await MadeCustomer(_store), await MadeCustomer(_store));
        (_account, _feedId) = await StartedFeed(_store);
        Assert.That(await Give(_first), Is.EqualTo(GiveAccountOutcome.Given));
        _time.Advance(TimeSpan.FromHours(1));
    }

    [Test]
    public async Task A_giving_ends_by_one_row_and_stays_as_it_was()
    {
        Assert.That(await Withdraw("w-1"), Is.EqualTo(WithdrawAccountOutcome.Withdrawn));

        var giving = (await Givings()).Single();
        var end = (await Ends()).Single();
        Assert.That(
            (end.GivingId, end.FeedId, end.RequestId, end.Reason, end.WithdrawnBy, end.WithdrawnAt),
            Is.EqualTo((giving.GivingId, _feedId, Mine("w-1"), Reason, "ben", Now.AddHours(1))));
        Assert.That((giving.CorporateCustomerId, giving.GivenBy, giving.GivenAt, giving.Follows), Is.EqualTo((_first, "ana", Now, (int?)null)));
        Assert.That(_log.At(LogLevel.Information).Single().Message, Does.Contain(_first).And.Contain(_account).And.Contain("ben"));
    }

    [Test]
    public async Task The_same_again_is_withdrawn_and_other_content_under_the_request_id_is_refused()
    {
        await Withdraw("w-1");
        var (other, _) = await StartedFeed(_store);

        Assert.That(await Withdraw("w-1"), Is.EqualTo(WithdrawAccountOutcome.Withdrawn));
        Assert.That(await Withdraw("w-1", reason: "Another reason"), Is.EqualTo(WithdrawAccountOutcome.RequestIdReused));
        Assert.That(await Withdraw("w-1", account: other), Is.EqualTo(WithdrawAccountOutcome.RequestIdReused));
        Assert.That(await Withdraw("w-1", customer: _second), Is.EqualTo(WithdrawAccountOutcome.RequestIdReused));

        Assert.That(await Ends(), Has.Count.EqualTo(1));
        Assert.That(_log.At(LogLevel.Information), Has.Count.EqualTo(1));
        Assert.That(_log.At(LogLevel.Warning), Has.Count.EqualTo(3));
    }

    [Test]
    public async Task Of_twenty_repeats_at_once_every_one_is_withdrawn_and_one_row_is_written()
    {
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Withdraw("w-1"))));

        Assert.That(outcomes, Has.All.EqualTo(WithdrawAccountOutcome.Withdrawn));
        Assert.That(await Ends(), Has.Count.EqualTo(1));
        Assert.That(_log.At(LogLevel.Information), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task An_account_that_is_not_the_corporate_customers_now_is_not_given()
    {
        var (nobodys, _) = await StartedFeed(_store);

        Assert.That(await Withdraw("w-1", account: Account()), Is.EqualTo(WithdrawAccountOutcome.NotGiven), "an account with no feed");
        Assert.That(await Withdraw("w-1", account: nobodys), Is.EqualTo(WithdrawAccountOutcome.NotGiven), "a feed that is given to nobody");
        Assert.That(await Withdraw("w-1", customer: _second), Is.EqualTo(WithdrawAccountOutcome.NotGiven), "a feed that is given to another");
        Assert.That(await Ends(), Is.Empty);

        Assert.That(await Withdraw("w-1"), Is.EqualTo(WithdrawAccountOutcome.Withdrawn), "a no uses up no request id");
        Assert.That(await Withdraw("w-2"), Is.EqualTo(WithdrawAccountOutcome.NotGiven), "a giving that has ended");
        Assert.That(await Ends(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task An_account_whose_feed_is_withdrawn_is_not_given()
    {
        await Withdrawn(_store, _account);

        Assert.That(await Withdraw("w-1"), Is.EqualTo(WithdrawAccountOutcome.NotGiven));
    }

    [Test]
    public async Task An_unknown_corporate_customer_comes_before_not_given()
    {
        Assert.That(await Withdraw("w-1", customer: CustomerId()), Is.EqualTo(WithdrawAccountOutcome.UnknownCorporateCustomer));
        Assert.That(await Withdraw("w-1", customer: CustomerId(), account: Account()), Is.EqualTo(WithdrawAccountOutcome.UnknownCorporateCustomer));
    }

    [TestCase("w 1", "local", "99-0001-0000002-000", Reason, WithdrawAccountOutcome.NotARequestId)]
    [TestCase("w-1", "Local", "99-0001-0000002-000", Reason, WithdrawAccountOutcome.NotACorporateCustomerId)]
    [TestCase("w-1", "local", "9900010000002000", Reason, WithdrawAccountOutcome.NotAnAccountNumber)]
    [TestCase("w-1", "local", "99-0001-0000002-000", "", WithdrawAccountOutcome.NotAReason)]
    [TestCase("w-1", "local", "99-0001-0000002-000", null, WithdrawAccountOutcome.NotAReason)]
    public async Task A_value_outside_its_form_is_refused_before_anything_is_read(string requestId, string customer, string account, string? reason, WithdrawAccountOutcome outcome)
    {
        // The store is on a server that does not exist: a read would be a fault.
        var nowhere = new SqlConnectionStringBuilder { DataSource = "nowhere.invalid", UserID = "u", Password = "p", ConnectTimeout = 1 }.ConnectionString;
        var withdrawing = new AccountWithdrawing(Contexts(nowhere), _time, _log);

        Assert.That(await withdrawing.Withdraw(requestId, customer, account, reason ?? new string('x', 141), "ben", CancellationToken.None), Is.EqualTo(outcome));
    }

    // ---- Given again ----

    [Test]
    public async Task After_the_end_the_account_is_given_to_another_and_later_to_the_first_again()
    {
        await Withdraw("w-1");

        Assert.That(await Give(_second), Is.EqualTo(GiveAccountOutcome.Given));
        Assert.That(await Give(_second), Is.EqualTo(GiveAccountOutcome.AlreadyGiven));
        Assert.That(await Give(_first), Is.EqualTo(GiveAccountOutcome.GivenToAnother));
        Assert.That(await Withdraw("w-2", customer: _second), Is.EqualTo(WithdrawAccountOutcome.Withdrawn));
        Assert.That(await Give(_first), Is.EqualTo(GiveAccountOutcome.Given));

        var givings = await Givings();
        Assert.That(givings.Select(giving => giving.CorporateCustomerId), Is.EqualTo(new[] { _first, _second, _first }));
        Assert.That(givings.Select(giving => giving.Follows), Is.EqualTo(new int?[] { null, givings[0].GivingId, givings[1].GivingId }));
        Assert.That((await Ends()).Select(end => end.GivingId), Is.EqualTo(new[] { givings[0].GivingId, givings[1].GivingId }));
    }

    [Test]
    public async Task The_first_request_sent_again_after_the_new_giving_is_withdrawn_and_the_new_giving_is_live()
    {
        await Withdraw("w-1");
        await Give(_second);

        Assert.That(await Withdraw("w-1"), Is.EqualTo(WithdrawAccountOutcome.Withdrawn));

        Assert.That(await Ends(), Has.Count.EqualTo(1));
        Assert.That(await Give(_second), Is.EqualTo(GiveAccountOutcome.AlreadyGiven));
    }

    [Test]
    public async Task Of_twenty_requests_at_once_after_an_end_one_is_given_the_account()
    {
        await Withdraw("w-1");

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(n => Task.Run(async () => (Customer: n % 2 == 0 ? _first : _second, Outcome: await Give(n % 2 == 0 ? _first : _second)))));

        var given = outcomes.Where(outcome => outcome.Outcome == GiveAccountOutcome.Given).ToList();
        Assert.That(given, Has.Count.EqualTo(1));
        Assert.That(outcomes.Count(outcome => outcome.Outcome == GiveAccountOutcome.AlreadyGiven && outcome.Customer == given[0].Customer), Is.EqualTo(9));
        Assert.That(outcomes.Count(outcome => outcome.Outcome == GiveAccountOutcome.GivenToAnother && outcome.Customer != given[0].Customer), Is.EqualTo(10));
        Assert.That(await Givings(), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Of_twenty_requests_at_once_one_ends_the_giving()
    {
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(n => Task.Run(() => Withdraw($"w-{n}"))));

        Assert.That(outcomes, Has.Exactly(1).EqualTo(WithdrawAccountOutcome.Withdrawn).And.Exactly(19).EqualTo(WithdrawAccountOutcome.NotGiven));
        Assert.That(await Ends(), Has.Count.EqualTo(1));
    }

    private Task<GiveAccountOutcome> Give(string customer) => new AccountGiving(Contexts(_store), _time).Give(customer, _account, "ana", CancellationToken.None);

    private Task<WithdrawAccountOutcome> Withdraw(string requestId, string? customer = null, string? account = null, string reason = Reason) =>
        new AccountWithdrawing(Contexts(_store), _time, _log).Withdraw(Mine(requestId), customer ?? _first, account ?? _account, reason, "ben", CancellationToken.None);

    /// <summary>A request id that no other test uses: the store keeps each one once.</summary>
    private string Mine(string requestId) => $"{requestId}-{_feedId}";

    private async Task<IReadOnlyList<CorporateCustomerAccountRecord>> Givings()
    {
        await using var context = Contexts(_store).Create();
        return await context.CorporateCustomerAccounts.AsNoTracking().Where(row => row.FeedId == _feedId).OrderBy(row => row.GivingId).ToListAsync();
    }

    private async Task<IReadOnlyList<AccountWithdrawalRecord>> Ends()
    {
        await using var context = Contexts(_store).Create();
        return await context.AccountWithdrawals.AsNoTracking().Where(row => row.FeedId == _feedId).OrderBy(row => row.GivingId).ToListAsync();
    }
}
