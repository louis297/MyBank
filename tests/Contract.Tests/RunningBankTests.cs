using System.Net.Http.Headers;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH3 R35 and CH4 R54: the reference consumer against a bank that is already running. It sends nothing but GET requests,
/// and knows no payment instruction. It is skipped without its three variables, and CI sets none of them.
/// </summary>
public sealed class RunningBankTests
{
    private const string AddressVariable = "MYBANK_TEST_BANK";
    private const string CredentialVariable = "MYBANK_TEST_BANK_CREDENTIAL";
    private const string AccountsVariable = "MYBANK_TEST_BANK_ACCOUNTS";

    [Test]
    public async Task The_reference_consumer_takes_the_whole_feed_of_each_account_and_the_same_again()
    {
        var address = Variable(AddressVariable, "the address at which a running bank-api serves the outward contract");
        var credential = Variable(CredentialVariable, "the secret of a credential of that bank");
        var accounts = Variable(AccountsVariable, "account numbers that the credential may use, with commas between them");

        var check = ResponseCheck.Real();
        var ids = new RunIds();
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        foreach (var account in accounts.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var consumer = new ReferenceConsumer(Send, account, ids, onlyReads: true);
            var pages = 0;
            ConsumerPage page;
            do
            {
                var pulled = await consumer.Pull();
                page = pulled.Page ?? throw new AssertionException($"{account}: the bank answered {pulled}");
                pages++;
            }
            while (page.Entries.Count > 0);

            await consumer.AskAgainForAll();
            await TestContext.Out.WriteLineAsync(
                $"{account}: {pages} pages, {consumer.Entries.Count} entries, statement balance {page.Balance} {page.Currency}, checked {page.CheckedDateTime ?? "never"}");
        }

        async Task<HttpResponseMessage> Send(HttpRequestMessage request)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
            var response = await client.SendAsync(request);
            var failures = await check.Check(response, BankUnderTest.ListEntries);
            Assert.That(failures, Is.Empty, $"{request.RequestUri}:\n{string.Join("\n", failures)}");
            return response;
        }
    }

    private static string Variable(string name, string holds)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            Assert.Ignore($"{name} is not set. It holds {holds}.");
        }

        return value!;
    }
}
