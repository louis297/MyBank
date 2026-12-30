using MyBank.FineractStandIn;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R8 and R16: what is read, in which order, one request at a time, and that nothing is written.</summary>
public sealed class OrderTests : ExtractFixture
{
    private const string One = "dateFormat=yyyy-MM-dd&locale=en&limit=1";
    private const string ById = "&limit=200&orderBy=id&sortOrder=ASC";

    [Test]
    public async Task The_small_bank_is_read_in_this_order_one_request_after_another()
    {
        Fill();

        await Extract();

        Assert.That(Bank.Requests.Select(request => request.PathAndQuery), Is.EqualTo(Expected()));
        Assert.That(Bank.MostAtOnce, Is.EqualTo(1));
    }

    [Test]
    public async Task Afterwards_the_stand_in_holds_what_it_held()
    {
        var bank = Fill();
        var before = Held(bank);

        await Extract();

        Assert.That(Held(bank), Is.EqualTo(before));
    }

    private static string Held(SmallBank bank) => string.Join('\n', new[] { SmallBank.Used, SmallBank.Blocked, SmallBank.PaidOut, SmallBank.Applied, SmallBank.Unused }
        .SelectMany(number => bank[number].Transactions.Select(transaction => transaction.ToString())
            .Append($"{number} {bank[number].Balance} {bank[number].InterestNotPosted} {bank[number].InterestAsAt} {bank[number].Entries.Count}")));

    private static IEnumerable<string> Expected()
    {
        yield return "/businessdate";
        yield return "/journalentries?limit=1";
        yield return $"/journalentries?fromDate=2026-12-06&{One}";
        yield return "/savingsproducts";
        yield return $"/clients?offset=0{ById}";
        yield return "/clients/1/identifiers";
        yield return "/clients/2/identifiers";
        yield return "/clients/3/identifiers";
        yield return $"/savingsaccounts?offset=0{ById}";
        for (var account = 1; account <= 5; account++)
        {
            yield return $"/savingsaccounts/{account}/transactions/search?offset=0{ById}";
        }

        yield return "/businessdate";
        yield return "/journalentries?limit=1";
    }
}
