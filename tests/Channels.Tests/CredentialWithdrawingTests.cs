using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Credentials;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH7 R17 to R19: withdrawing a credential, replacing one, and reading those of a corporate customer.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class CredentialWithdrawingTests
{
    private readonly ListLogger<CredentialWithdrawing> _log = new();
    private readonly FakeTimeProvider _time = new(Now);
    private string _store = string.Empty;
    private string _customer = string.Empty;

    [SetUp]
    public async Task MakeACorporateCustomer()
    {
        _store = (await TestRun.SharedDatabase()).Channels;
        _customer = await MadeCustomer(_store);
    }

    [Test]
    public async Task A_live_credential_is_withdrawn_with_the_operator_and_the_time_and_one_entry_is_logged()
    {
        var secret = await Issued();
        _time.Advance(TimeSpan.FromHours(1));

        Assert.That(await Withdraw(secret.Id.Text), Is.EqualTo(WithdrawOutcome.Withdrawn));

        var row = await Row(secret.Id);
        Assert.That((row.WithdrawnAt, row.WithdrawnBy), Is.EqualTo(((DateTimeOffset?)Now.AddHours(1), "ben")));
        Assert.That((row.IssuedAt, row.IssuedBy, row.SecretHash), Is.EqualTo((Now, "ana", secret.Hash.ToBytes())));
        Assert.That(_log.At(LogLevel.Information).Single().Message, Does.Contain(secret.Id.Text).And.Contain(_customer).And.Contain("ben"));
    }

    [Test]
    public async Task A_second_withdrawal_changes_nothing_and_logs_nothing()
    {
        var secret = await Issued();
        await Withdraw(secret.Id.Text);
        _time.Advance(TimeSpan.FromHours(1));

        Assert.That(await Withdraw(secret.Id.Text, "cy"), Is.EqualTo(WithdrawOutcome.AlreadyWithdrawn));

        var row = await Row(secret.Id);
        Assert.That((row.WithdrawnAt, row.WithdrawnBy), Is.EqualTo(((DateTimeOffset?)Now, "ben")));
        Assert.That(_log.Entries, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Of_twenty_withdrawals_at_once_one_withdraws()
    {
        var secret = await Issued();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Withdraw(secret.Id.Text))));

        Assert.That(outcomes.Count(outcome => outcome == WithdrawOutcome.Withdrawn), Is.EqualTo(1));
        Assert.That(outcomes.Count(outcome => outcome == WithdrawOutcome.AlreadyWithdrawn), Is.EqualTo(19));
    }

    [Test]
    public async Task An_id_that_no_credential_has_is_unknown_and_another_text_is_refused_before_anything_is_read()
    {
        Assert.That(await Withdraw(RandomNumberGenerator.GetHexString(32, lowercase: true)), Is.EqualTo(WithdrawOutcome.UnknownCredential));

        var nowhere = new CredentialWithdrawing(Contexts("Server=nowhere.invalid;Connect Timeout=1"), _time, _log);
        Assert.That(await nowhere.Withdraw(new string('a', 31), "ben", CancellationToken.None), Is.EqualTo(WithdrawOutcome.NotACredentialId));
    }

    [Test]
    public async Task With_its_last_credential_withdrawn_a_corporate_customer_keeps_its_accounts_and_is_issued_another()
    {
        var secret = await Issued();
        var (account, feedId) = await StartedFeed(_store);
        await new Customers.AccountGiving(Contexts(_store), _time).Give(_customer, account, "ana", CancellationToken.None);

        Assert.That(await Withdraw(secret.Id.Text), Is.EqualTo(WithdrawOutcome.Withdrawn));

        Assert.That(await Customer(_store, _customer), Is.Not.Null);
        Assert.That((await Given(_store, feedId))!.CorporateCustomerId, Is.EqualTo(_customer));
        Assert.That((await Row((await Issued()).Id)).Slot, Is.EqualTo(1));
    }

    [Test]
    public async Task Replaced_the_second_is_live_and_a_third_gets_the_slot_of_the_first()
    {
        var first = await Issued();
        var second = await Issued();

        Assert.That(await Withdraw(first.Id.Text), Is.EqualTo(WithdrawOutcome.Withdrawn));
        var third = await Issued();

        Assert.That((await Row(second.Id)).WithdrawnAt, Is.Null);
        Assert.That(((await Row(first.Id)).Slot, (await Row(third.Id)).Slot), Is.EqualTo(((byte)1, (byte)1)));
    }

    [Test]
    public async Task Reading_gives_every_credential_the_oldest_first_with_who_withdrew_it_and_when()
    {
        var first = await Issued();
        _time.Advance(TimeSpan.FromHours(1));
        await Withdraw(first.Id.Text);
        _time.Advance(TimeSpan.FromHours(1));
        var second = await Issued();
        await Issued(await MadeCustomer(_store));

        var read = await Read(_customer);

        Assert.That(read, Is.InstanceOf<ReadCredentialsOutcome.Found>());
        Assert.That(((ReadCredentialsOutcome.Found)read).Credentials, Is.EqualTo(new[]
        {
            new CredentialReport(first.Id.Text, "ana", Now, "ben", Now.AddHours(1)),
            new CredentialReport(second.Id.Text, "ana", Now.AddHours(2), null, null),
        }));
    }

    [Test]
    public async Task Reading_gives_an_empty_list_an_unknown_corporate_customer_or_a_refusal_of_the_text()
    {
        Assert.That(((ReadCredentialsOutcome.Found)await Read(_customer)).Credentials, Is.Empty);
        Assert.That(await Read(CustomerId()), Is.EqualTo(new ReadCredentialsOutcome.UnknownCorporateCustomer()));
        Assert.That(
            await new CredentialReading(Contexts("Server=nowhere.invalid;Connect Timeout=1")).Read("Harbour", CancellationToken.None),
            Is.EqualTo(new ReadCredentialsOutcome.NotACorporateCustomerId()));
    }

    private Task<WithdrawOutcome> Withdraw(string id, string operatorName = "ben") =>
        new CredentialWithdrawing(Contexts(_store), _time, _log).Withdraw(id, operatorName, CancellationToken.None);

    private Task<ReadCredentialsOutcome> Read(string customer) => new CredentialReading(Contexts(_store)).Read(customer, CancellationToken.None);

    private async Task<Secret> Issued(string? customer = null)
    {
        var request = "r-" + RandomNumberGenerator.GetHexString(16, lowercase: true);
        var outcome = await new CredentialIssuing(Contexts(_store), _time, new ListLogger<CredentialIssuing>()).Issue(customer ?? _customer, request, "ana", CancellationToken.None);
        Assert.That(outcome, Is.InstanceOf<IssueOutcome.Issued>());
        return ((IssueOutcome.Issued)outcome).Secret;
    }

    private async Task<CredentialRecord> Row(CredentialId id)
    {
        await using var context = Contexts(_store).Create();
        return await context.Credentials.AsNoTracking().SingleAsync(row => row.CredentialId == id.Text);
    }
}
