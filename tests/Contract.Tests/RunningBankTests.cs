namespace MyBank.Contract.Tests;

/// <summary>
/// CH3 R35, CH4 R54 and CH8 R33: the reference consumer against a bank that is already running. It sends nothing but GET
/// requests, and knows no payment instruction. It is skipped without its three variables, and CI sets none of them.
/// </summary>
public sealed class RunningBankTests
{
    private const string AddressVariable = "MYBANK_TEST_BANK";
    private const string CredentialVariable = "MYBANK_TEST_BANK_CREDENTIAL";
    private const string AccountsVariable = "MYBANK_TEST_BANK_ACCOUNTS";

    [Test]
    public async Task The_reference_consumer_takes_the_whole_feed_of_each_account_and_the_same_again_and_its_statements()
    {
        var address = Variable(AddressVariable, "the address at which a running bank-api serves the outward contract");
        var credential = Variable(CredentialVariable, "the secret of a credential that an operator of that bank issued");
        var accounts = Variable(AccountsVariable, "account numbers that the credential may use, with commas between them");

        var check = ResponseCheck.Real();
        var ids = new RunIds();
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        foreach (var account in accounts.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var consumer = new ReferenceConsumer(Send, account, credential, ids, onlyReads: true);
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
            var (statements, notMade) = await ReadStatements(consumer);
            await TestContext.Out.WriteLineAsync(
                $"{account}: {pages} pages, {consumer.Entries.Count} entries, statement balance {page.Balance} {page.Currency}, checked {page.CheckedDateTime ?? "never"}, "
                + $"{statements} statements, {notMade} dates not made");
        }

        async Task<HttpResponseMessage> Send(HttpRequestMessage request)
        {
            var response = await client.SendAsync(request);
            var failures = await check.Check(response, BankUnderTest.OperationOf(request));
            Assert.That(failures, Is.Empty, $"{request.RequestUri}:\n{string.Join("\n", failures)}");
            return response;
        }
    }

    /// <summary>
    /// Asks for the statement of each booking date among the entries, in order. Gives back how many statements it read, and for
    /// how many dates there is none yet: the date has not ended, or the feed is stopped.
    /// </summary>
    private static async Task<(int Statements, int NotMade)> ReadStatements(ReferenceConsumer consumer)
    {
        var (statements, notMade) = (0, 0);
        foreach (var date in consumer.Entries.Select(entry => entry.BookingDate).Distinct().Order(StringComparer.Ordinal))
        {
            var stated = await consumer.AskStatement(date);
            if (stated.Statement is not null)
            {
                statements++;
            }
            else if (stated.Kind is "statementNotReady" or "feedStopped")
            {
                notMade++;
            }
            else
            {
                throw new AssertionException($"{consumer.Account}, the statement of {date}: the bank answered {stated}");
            }
        }

        return (statements, notMade);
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
