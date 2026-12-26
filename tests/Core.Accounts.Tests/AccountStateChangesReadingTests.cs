using System.Net;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.Tests.Support;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE5 R14, and R17 for its route: the changes of state of an account, in pages of 100.</summary>
public sealed class AccountStateChangesReadingTests : OperatorRouteFixture
{
    private const string Accounts = "/operator/core/accounts";

    [Test]
    public async Task The_changes_of_an_account_are_read_in_the_order_in_which_they_were_made()
    {
        await InNovember();
        var (account, another) = (await NewAccount(), await NewAccount());
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant, reason: "Gone away"));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(another, AccountState.Dormant));
        await OnDate(November(3));
        await Changed(AccountState.Dormant, AccountState.Open, ChangeState(account, AccountState.Open, reason: "Back again", askedBy: "ana"));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(account, AccountState.Closed));
        var ids = (await Changes(account)).Select(row => AccountStateChangeId.Of(row.AccountStateChangeId)).ToList();

        var read = (await Read(account))!;

        Assert.That(read.Changes, Is.EqualTo(new[]
        {
            new AccountStateChange(ids[0], AccountState.Open, AccountState.Dormant, StatedReason.Of("Gone away"), November(1), "local", Afternoon),
            new AccountStateChange(ids[1], AccountState.Dormant, AccountState.Open, StatedReason.Of("Back again"), November(3), "ana", Afternoon),
            new AccountStateChange(ids[2], AccountState.Open, AccountState.Closed, StatedReason.Of("Test change"), November(3), "local", Afternoon),
        }));
        Assert.That(read.More, Is.False);
        Assert.That((await Read(account, ids[0].Value))?.Changes, Is.EqualTo(read.Changes.Skip(1)));
        Assert.That((await Read(account, ids[2].Value))?.Changes, Is.Empty);
        Assert.That(typeof(AccountStateChange).GetProperties().Select(property => property.Name), Has.None.Contains("Request"));
    }

    [Test]
    public async Task An_account_whose_state_never_changed_has_none_and_a_number_that_no_account_has_reads_nothing()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();

        var read = await Read(account);

        Assert.That((read?.Changes.Count, read?.More), Is.EqualTo(((int?)0, (bool?)false)));
        Assert.That(await Read(AccountNumber.Of($"{account.Value[..^3]}001")), Is.Null);
        Assert.That(async () => await Read(account, -1), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public async Task A_page_has_a_hundred_changes_and_says_whether_there_are_more()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        for (var change = 0; change < 65; change++)
        {
            await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));
            await Changed(AccountState.Dormant, AccountState.Open, ChangeState(account, AccountState.Open));
        }

        var first = (await Read(account))!;
        Assert.That((first.Changes.Count, first.More), Is.EqualTo((100, true)));
        var second = (await Read(account, first.Changes[^1].Id.Value))!;

        Assert.That((second.Changes.Count, second.More), Is.EqualTo((30, false)));
        Assert.That(first.Changes.Concat(second.Changes).Select(its => its.Id.Value), Is.EqualTo((await Changes(account)).Select(row => row.AccountStateChangeId)));
        Assert.That((await Read(account, first.Changes[29].Id.Value))?.More, Is.False, "the last hundred, to the last one");
        Assert.That((await Read(account, first.Changes[28].Id.Value))?.More, Is.True);
    }

    [Test]
    public async Task The_changes_are_read_while_the_core_takes_no_business()
    {
        await InFastForward();
        var account = await NewAccount();
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));
        await StartAlone();

        Assert.That((await Read(account))?.Changes, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task The_route_gives_a_page()
    {
        await InNovember();
        await Start();
        var account = await NewAccount();
        await Answers(Program.Get($"{Accounts}/{account}/state-changes/0"), $$"""{"outcome":"found","accountNumber":"{{account}}","stateChanges":[],"more":false}""");
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant, reason: "Gone away"));
        await Changed(AccountState.Dormant, AccountState.Open, ChangeState(account, AccountState.Open, askedBy: "ana"));
        var ids = (await Changes(account)).Select(row => row.AccountStateChangeId).ToList();
        var first =
            $$"""{"accountStateChangeId":"{{ids[0]}}","fromAccountState":"open","accountState":"dormant","reason":"Gone away","changedDate":"2026-11-01","changedBy":"local","changedDateTime":"2027-03-01T02:00:00Z"}""";
        var second =
            $$"""{"accountStateChangeId":"{{ids[1]}}","fromAccountState":"dormant","accountState":"open","reason":"Test change","changedDate":"2026-11-01","changedBy":"ana","changedDateTime":"2027-03-01T02:00:00Z"}""";

        await Answers(Program.Get($"{Accounts}/{account}/state-changes/0"), $$"""{"outcome":"found","accountNumber":"{{account}}","stateChanges":[{{first}},{{second}}],"more":false}""");
        await Answers(Program.Get($"{Accounts}/{account}/state-changes/{ids[0]}"), $$"""{"outcome":"found","accountNumber":"{{account}}","stateChanges":[{{second}}],"more":false}""");
        await Answers(Program.Get($"{Accounts}/{account.Value[..^3]}001/state-changes/0"), """{"outcome":"unknownAccount"}""");
    }

    [Test]
    public async Task The_route_says_whether_there_are_more()
    {
        await OnTheSharedDatabase();
        await Start();
        var account = await NewAccount();
        for (var change = 0; change < 51; change++)
        {
            await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));
            await Changed(AccountState.Dormant, AccountState.Open, ChangeState(account, AccountState.Open));
        }

        Assert.That((await Program.Get($"{Accounts}/{account}/state-changes/0")).Body, Does.EndWith(""","more":true}"""));
    }

    [Test]
    public async Task A_path_outside_its_form_answers_400_and_no_good_credential_401()
    {
        await OnTheSharedDatabase();
        await Start();
        var account = await NewAccount();

        foreach (var after in new[] { "-1", "01", "abc", "9999999999999999999" })
        {
            AssertInvalid(await Program.Get($"{Accounts}/{account}/state-changes/{after}"), "afterAccountStateChangeId");
        }

        AssertInvalid(await Program.Get($"{Accounts}/99-0001-0500008-000/state-changes/0"), "accountNumber");
        WithNoGoodCredential();
        Assert.That((await Program.Get($"{Accounts}/{account}/state-changes/0")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private Task<AccountStateChangePage?> Read(AccountNumber account, long after = 0) =>
        new AccountStateChangesReading(AccountsStore.Contexts(Database.Core)).Read(account, after, CancellationToken.None);
}
