using System.Net;
using System.Text.Json.Nodes;
using static MyBank.Contract.Tests.PaymentInstructionTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH10 R29 and R47: the bank ends a corporate customer's use of an account, and gives the account again, as a client sees it,
/// once for each backend. Each test has accounts of its own.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class EndedUseTests(string backend)
{
    [Test]
    public async Task After_the_end_every_request_gets_unknownAccount_as_for_an_account_of_another_and_all_is_good_again_once_given_back()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, consumer) = await Funded(bank);
        var ofAnother = await bank.ServedAccount(customer: BankUnderTest.Second);
        var earlier = Instruction();
        var answer = await Accepted(consumer, earlier);
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        var (cursor, held) = (consumer.Cursor!, consumer.Entries.Count);

        await bank.EndUse(account.Number, BankUnderTest.First);

        foreach (var (operation, path, body) in new (string, string, byte[]?)[]
                 {
                     (BankUnderTest.ListEntries, "entries", null),
                     (BankUnderTest.ListEntries, $"entries?cursor={cursor}", null),
                     (BankUnderTest.GetStatement, "statements/2026-12-06", null),
                     (BankUnderTest.SendPaymentInstruction, "payment-instructions", Instruction().Body()),
                     (BankUnderTest.SendPaymentInstruction, "payment-instructions", earlier.Body()),
                 })
        {
            var (status, text) = await Ask(bank, account.Number, operation, path, body);
            Assert.That(status, Is.EqualTo(HttpStatusCode.NotFound), $"{path}: {text}");
            Assert.That(text, Does.Contain("\"unknownAccount\""));
            Assert.That(await Ask(bank, ofAnother.Number, operation, path, body), Is.EqualTo((status, text)), path);
        }

        Assert.That(await account.MovementsAskedFor(), Is.EqualTo(1));
        await account.Credit(5m);
        await bank.Give(account, BankUnderTest.First);

        Assert.That(await Accepted(consumer, earlier), Is.EqualTo(answer));
        Assert.That(consumer.Cursor, Is.EqualTo(cursor));
        await consumer.PullUntil(_ => consumer.Entries.Count > held);
        Assert.That(consumer.Entries[^1].Amount, Is.EqualTo("5.00"));
        await Accepted(consumer, Instruction("1.00"));
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        await consumer.AskAgainForAll();
    }

    /// <summary>The first sent no instruction: a reference consumer refuses a debit of an instruction that it never sent (CH4 R53).</summary>
    [Test]
    public async Task Another_corporate_customer_that_is_given_the_account_reads_the_same_feed_from_its_start()
    {
        var bank = await BankUnderTest.Shared(backend);
        var (account, first) = await Funded(bank);
        await account.Credit(25m);
        await first.PullUntil(_ => first.Entries.Count == 2);

        await bank.EndUse(account.Number, BankUnderTest.First);
        await bank.Give(account, BankUnderTest.Second);

        var second = bank.Consumer(account.Number, BankUnderTest.Second, new RunIds());
        await second.PullUntil(_ => second.Entries.Count == 2);
        Assert.That(second.Entries, Is.EqualTo(first.Entries));
        var (status, _) = await Ask(bank, account.Number, BankUnderTest.ListEntries, "entries", null);
        Assert.That(status, Is.EqualTo(HttpStatusCode.NotFound), "it is no longer the first's");
    }

    /// <summary>Sends a request of <c>first</c>, and gives back the status and the body, without the trace id, which no two share.</summary>
    private static async Task<(HttpStatusCode Status, string Body)> Ask(BankUnderTest bank, string account, string operation, string path, byte[]? body)
    {
        using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, $"/v1/accounts/{account}/{path}");
        if (body is not null)
        {
            request.Content = new ByteArrayContent(body);
            request.Content.Headers.ContentType = new("application/json");
        }

        using var response = await bank.Send(BankUnderTest.First, request, operation);
        var json = (JsonObject)JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        json.Remove("traceId");
        return (response.StatusCode, json.ToJsonString());
    }
}
