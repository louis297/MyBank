using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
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

/// <summary>CH7 R15 and R16: issuing a credential to a corporate customer.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class CredentialIssuingTests
{
    private readonly ListLogger<CredentialIssuing> _log = new();
    private string _store = string.Empty;
    private string _customer = string.Empty;

    [SetUp]
    public async Task MakeACorporateCustomer()
    {
        _store = (await TestRun.SharedDatabase()).Channels;
        _customer = await MadeCustomer(_store);
    }

    [Test]
    public async Task The_first_and_the_second_credential_are_issued_each_in_a_slot_of_its_own()
    {
        var (one, two) = (Request(), Request());

        var first = await Issued(one);
        var second = await Issued(two);

        Assert.That(second.Id, Is.Not.EqualTo(first.Id));
        Assert.That(second.Text, Is.Not.EqualTo(first.Text));
        var rows = await Rows();
        Assert.That(
            rows.Select(row => (row.CredentialId, row.Slot, row.RequestId, row.IssuedBy, row.IssuedAt, row.WithdrawnAt, row.WithdrawnBy)),
            Is.EqualTo(new[]
            {
                (first.Id.Text, (byte)1, one, "local", Now, (DateTimeOffset?)null, (string?)null),
                (second.Id.Text, (byte)2, two, "local", Now, null, null),
            }));
        Assert.That(rows.Select(row => row.SecretHash), Is.EqualTo(new[] { first.Hash.ToBytes(), second.Hash.ToBytes() }));
    }

    [Test]
    public async Task With_two_live_none_is_issued_and_the_request_id_is_not_used_up()
    {
        var first = await Issued(Request());
        await Issued(Request());
        var third = Request();

        Assert.That(await Issue(third), Is.EqualTo(new IssueOutcome.TwoLive()));
        Assert.That(await Rows(), Has.Count.EqualTo(2));

        await Withdraw(first.Id);
        var issued = await Issued(third);
        Assert.That((await Rows()).Single(row => row.CredentialId == issued.Id.Text).Slot, Is.EqualTo(1), "the slot of the one that was withdrawn");
    }

    [Test]
    public async Task A_repeat_gives_the_credential_id_and_no_secret_also_after_the_credential_was_withdrawn()
    {
        var request = Request();
        var first = await Issued(request);

        Assert.That(await Issue(request), Is.EqualTo(new IssueOutcome.AlreadyIssued(first.Id)));
        await Withdraw(first.Id);
        Assert.That(await Issue(request), Is.EqualTo(new IssueOutcome.AlreadyIssued(first.Id)));

        Assert.That(await Rows(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_request_id_of_another_corporate_customer_is_reused_and_logs_one_warning()
    {
        var request = Request();
        await Issued(request);
        var other = await MadeCustomer(_store);

        Assert.That(await Issue(request, other), Is.EqualTo(new IssueOutcome.RequestIdReused()));

        Assert.That(await Rows(other), Is.Empty);
        Assert.That(_log.At(LogLevel.Warning).Single().Message, Does.Contain(request).And.Contain(other));
    }

    [Test]
    public async Task For_a_corporate_customer_that_is_not_there_none_is_issued_and_the_request_id_is_not_used_up()
    {
        var request = Request();

        Assert.That(await Issue(request, CustomerId()), Is.EqualTo(new IssueOutcome.UnknownCorporateCustomer()));

        await Issued(request);
    }

    [Test]
    public async Task Of_two_at_once_with_one_request_id_one_issues_and_the_other_is_a_repeat()
    {
        for (var round = 0; round < 10; round++)
        {
            var (request, customer) = (Request(), await MadeCustomer(_store));

            var outcomes = await AtOnce(customer, request, request);

            Assert.That(outcomes.OfType<IssueOutcome.Issued>().Count(), Is.EqualTo(1));
            var issued = outcomes.OfType<IssueOutcome.Issued>().Single();
            Assert.That(outcomes.OfType<IssueOutcome.AlreadyIssued>().Single().Id, Is.EqualTo(issued.Secret.Id));
            Assert.That(await Rows(customer), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task Of_two_at_once_for_one_free_slot_one_issues_and_for_two_free_slots_both_do()
    {
        for (var round = 0; round < 10; round++)
        {
            var customer = await MadeCustomer(_store);
            Assert.That(await AtOnce(customer, Request(), Request()), Is.All.InstanceOf<IssueOutcome.Issued>());
            Assert.That((await Rows(customer)).Select(row => row.Slot), Is.EquivalentTo(new byte[] { 1, 2 }));

            var other = await MadeCustomer(_store);
            Assert.That(await Issue(Request(), other), Is.InstanceOf<IssueOutcome.Issued>());
            var outcomes = await AtOnce(other, Request(), Request());
            Assert.That(outcomes.OfType<IssueOutcome.Issued>().Count(), Is.EqualTo(1));
            Assert.That(outcomes.OfType<IssueOutcome.TwoLive>().Count(), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task Of_twenty_at_once_for_one_corporate_customer_two_are_issued_and_the_others_find_two_live()
    {
        var outcomes = await AtOnce(_customer, [.. Enumerable.Range(0, 20).Select(_ => Request())]);

        Assert.That(outcomes.OfType<IssueOutcome.Issued>().Count(), Is.EqualTo(2));
        Assert.That(outcomes.OfType<IssueOutcome.TwoLive>().Count(), Is.EqualTo(18));
    }

    [Test]
    public async Task Text_outside_its_form_is_refused_before_anything_is_read()
    {
        var nowhere = new CredentialIssuing(Contexts("Server=nowhere.invalid;Connect Timeout=1"), new FakeTimeProvider(Now), _log);

        Assert.That(await nowhere.Issue("Harbour", Request(), "local", CancellationToken.None), Is.EqualTo(new IssueOutcome.NotACorporateCustomerId()));
        Assert.That(await nowhere.Issue(_customer, new string('r', 36), "local", CancellationToken.None), Is.EqualTo(new IssueOutcome.NotARequestId()));
    }

    [Test]
    public async Task Each_credential_issued_logs_one_entry_and_none_holds_the_secret()
    {
        var request = Request();
        var secret = await Issued(request);
        await Issue(request);

        Assert.That(_log.At(LogLevel.Information).Single().Message, Does.Contain(secret.Id.Text).And.Contain(_customer).And.Contain("local"));
        Assert.That(_log.Entries.Select(entry => entry.Message), Has.None.Contains(secret.Text[33..]));
    }

    private static string Request() => "r-" + RandomNumberGenerator.GetHexString(16, lowercase: true);

    private Task<IssueOutcome> Issue(string request, string? customer = null) =>
        new CredentialIssuing(Contexts(_store), new FakeTimeProvider(Now), _log).Issue(customer ?? _customer, request, "local", CancellationToken.None);

    private async Task<Secret> Issued(string request)
    {
        var outcome = await Issue(request);
        Assert.That(outcome, Is.InstanceOf<IssueOutcome.Issued>());
        return ((IssueOutcome.Issued)outcome).Secret;
    }

    private async Task<IReadOnlyList<IssueOutcome>> AtOnce(string customer, params string[] requests)
    {
        using var together = new Barrier(requests.Length);
        return await Task.WhenAll(requests.Select(request => Task.Factory.StartNew(
            () =>
            {
                together.SignalAndWait();
                return Issue(request, customer);
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap()));
    }

    /// <summary>The credentials of a corporate customer, by their slots.</summary>
    private async Task<IReadOnlyList<CredentialRecord>> Rows(string? customer = null)
    {
        var whose = customer ?? _customer;
        await using var context = Contexts(_store).Create();
        return await context.Credentials.AsNoTracking().Where(row => row.CorporateCustomerId == whose).OrderBy(row => row.Slot).ToListAsync();
    }

    private async Task Withdraw(CredentialId id)
    {
        await using var connection = new SqlConnection(_store);
        await connection.OpenAsync();
        await using var command = new SqlCommand("UPDATE channels.Credential SET WithdrawnAt = SYSDATETIMEOFFSET(), WithdrawnBy = N'ben' WHERE CredentialId = @id", connection);
        command.Parameters.AddWithValue("@id", id.Text);
        Assert.That(await command.ExecuteNonQueryAsync(), Is.EqualTo(1));
    }
}
