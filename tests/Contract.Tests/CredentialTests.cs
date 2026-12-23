using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using static MyBank.Contract.Tests.PaymentInstructionTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH7 R2 to R5, R10 to R12 and R18: a credential as a client sees it, once for each backend, in the bank under test that the
/// tests share. A test that issues or withdraws a credential has a corporate customer of its own. Every response passes
/// through the check of CH1 R27.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class CredentialTests(string backend)
{
    [Test]
    public async Task Every_request_with_no_good_credential_gets_one_answer()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (customer, credential) = await bank.NewCorporateCustomer();
        var account = await bank.ServedAccount(customer: customer);
        var secret = credential.Secret;
        var withdrawn = await bank.Issue(customer);
        await bank.Withdraw(withdrawn);
        Assert.That((await Pull(bank, account, secret)).Status, Is.EqualTo(HttpStatusCode.OK));

        var answers = new List<(HttpStatusCode, string)>();
        foreach (var presented in new[]
        {
            null,
            "wrong-secret-of-nobody-at-all-000",
            $"{new string('0', 32)}{secret[32..]}",
            secret[..^1] + (secret[^1] == 'A' ? 'E' : 'A'),
            withdrawn.Secret,
        })
        {
            answers.Add(await Pull(bank, account, presented));
        }

        Assert.That(answers.Distinct().Count(), Is.EqualTo(1), string.Join("\n", answers));
        Assert.That(answers[0].Item1, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(answers[0].Item2, Does.Contain("unauthenticated"));
    }

    [Test]
    public async Task The_credential_comes_before_the_path_the_method_and_the_body()
    {
        var bank = await BankUnderTest.Shared(backend);
        var account = await bank.ServedAccount();
        var feed = $"/v1/accounts/{account.Number}/entries";

        foreach (var (method, path) in new[] { ("GET", "/v1/nothing"), ("POST", feed), ("POST", $"/v1/accounts/{account.Number}/payment-instructions") })
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (method == "POST")
            {
                request.Content = new StringContent("no JSON", Encoding.UTF8, "application/json");
            }

            var (status, body) = await Send(bank, request, secret: null, operation: null);
            Assert.That(status, Is.EqualTo(HttpStatusCode.Unauthorized), $"{method} {path}: {body}");
        }
    }

    [Test]
    public async Task Replacing_a_credential_changes_nothing_that_a_client_holds()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (customer, first) = await bank.NewCorporateCustomer();
        var (account, consumer) = await Funded(bank, customer: customer);
        var instruction = Instruction();
        var answer = await Accepted(consumer, instruction);

        var second = await bank.Issue(customer);
        Assert.That(
            new[] { (await Pull(bank, account, first.Secret)).Status, (await Pull(bank, account, second.Secret)).Status },
            Is.EqualTo(new[] { HttpStatusCode.OK, HttpStatusCode.OK }), "both are good until the first is withdrawn");
        consumer.GiveSecret(second.Secret);
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        Assert.That(consumer.Entries, Has.Count.EqualTo(2));

        await bank.Withdraw(first);
        Assert.That((await Pull(bank, account, first.Secret)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await Accepted(consumer, instruction), Is.EqualTo(answer));
        var other = await consumer.Send(instruction with { Amount = "601.00" });
        Assert.That((other.Status, other.Kind), Is.EqualTo((HttpStatusCode.Conflict, "instructionIdReused")), other.ToString());
        Assert.That((await consumer.AskAgainFromTheStart()).Page!.Entries, Has.Count.EqualTo(2));
        await consumer.AskAgainForAll();
        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
    }

    [Test]
    public async Task With_its_last_credential_withdrawn_a_client_is_out_and_goes_on_under_a_new_one()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (customer, only) = await bank.NewCorporateCustomer();
        var (account, consumer) = await Funded(bank, customer: customer);

        await bank.Withdraw(only);
        var refused = await consumer.Pull();
        Assert.That((refused.Status, refused.Kind), Is.EqualTo((HttpStatusCode.Unauthorized, "unauthenticated")));

        await account.Credit(2m);
        consumer.GiveSecret((await bank.Issue(customer)).Secret);
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);
        await consumer.AskAgainForAll();
    }

    [Test]
    public async Task A_third_live_credential_is_not_issued()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (customer, _) = await bank.NewCorporateCustomer();
        await bank.Issue(customer);

        Assert.That((await bank.AskToIssue(customer)).GetProperty("outcome").GetString(), Is.EqualTo("twoLive"));
    }

    private static async Task<(HttpStatusCode Status, string Body)> Pull(BankUnderTest bank, ITestAccount account, string? secret)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/v1/accounts/{account.Number}/entries");
        return await Send(bank, request, secret, BankUnderTest.ListEntries);
    }

    /// <summary>Sends a request, and gives back the status and the body without its trace id. A 401 says how to present a credential.</summary>
    private static async Task<(HttpStatusCode Status, string Body)> Send(BankUnderTest bank, HttpRequestMessage request, string? secret, string? operation)
    {
        using var response = await bank.Send(secret is null ? null : new AuthenticationHeaderValue("Bearer", secret), request, operation);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            Assert.That(response.Headers.WwwAuthenticate.Select(header => header.ToString()), Is.EqualTo(new[] { "Bearer" }));
        }

        var body = (JsonObject)JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        body.Remove("traceId");
        return (response.StatusCode, body.ToJsonString());
    }
}
