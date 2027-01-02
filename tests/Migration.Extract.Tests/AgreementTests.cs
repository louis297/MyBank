using MyBank.FineractStandIn;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R11: reads that do not agree show that Fineract was written to while it was read, and the extract fails.</summary>
public sealed class AgreementTests : ExtractFixture
{
    private static bool IsLastPart(StandInRequest request, string path) => request.PathAndQuery == path;

    [Test]
    public async Task A_customer_that_is_added_between_two_pages_of_the_list()
    {
        Fill();
        AddPeople(250);
        Bank.Before(request => request.Path == "/clients", () => Bank.AddPerson("C999999", "Late", "Comer", SmallBank.Closed), nth: 2);

        await WasWrittenWhileRead("/clients?offset=200");
    }

    [Test]
    public async Task An_entry_that_comes_a_second_time()
    {
        Fill();
        AddPeople(250);
        Bank.AnswerNextWith(
            200, """{"totalFilteredRecords":253,"pageItems":[{"id":1,"externalId":"C000001"}]}""", request => request.PathAndQuery.StartsWith("/clients?offset=200", StringComparison.Ordinal));

        await WasWrittenWhileRead("a second time");
    }

    [Test]
    public async Task A_page_with_no_entry_before_the_total_is_reached()
    {
        Bank.BusinessDate = SmallBank.Open;
        Bank.AnswerNextWith(200, """{"totalFilteredRecords":2,"pageItems":[{"id":1,"externalId":"C000001","timeline":{}, "status":{"code":"clientStatusType.active"}}]}""", request => request.Path == "/clients");
        Bank.AnswerNextWith(200, """{"totalFilteredRecords":2,"pageItems":[]}""", request => request.PathAndQuery.StartsWith("/clients?offset=200", StringComparison.Ordinal));

        await WasWrittenWhileRead("1 of 2");
    }

    [Test]
    public async Task A_deposit_that_is_booked_just_before_the_last_read_of_the_journal()
    {
        var bank = Fill();
        Bank.Before(request => IsLastPart(request, "/journalentries?limit=1&orderBy=id&sortOrder=DESC"), () => bank[SmallBank.Used].Deposit(1m), nth: 2);

        await WasWrittenWhileRead("journal entries");
    }

    [Test]
    public async Task A_business_date_that_moves_just_before_the_last_read_of_it()
    {
        Fill();
        Bank.Before(request => request.Path == "/businessdate", () => Bank.BusinessDate = SmallBank.Open.AddDays(1), nth: 2);

        await WasWrittenWhileRead("2026-12-07");
    }

    [Test]
    public async Task An_account_of_a_customer_that_the_list_did_not_give()
    {
        Fill()[SmallBank.Used].ClientId = 77;

        await WasWrittenWhileRead(SmallBank.Used, "customer");
    }

    [Test]
    public async Task An_account_on_a_product_that_the_list_did_not_give()
    {
        Fill();
        Bank.AnswerNextWith(200, "[]", request => request.Path == "/savingsproducts");

        await WasWrittenWhileRead(SmallBank.Used, "product");
    }

    private void AddPeople(int count)
    {
        for (var n = 0; n < count; n++)
        {
            Bank.AddPerson($"C{100_000 + n}", "Ana", "Kahu", SmallBank.Closed);
        }
    }

    private async Task WasWrittenWhileRead(params string[] named)
    {
        Assert.That(await Extract(), Is.EqualTo(1));
        Assert.That(Error.ToString(), Does.Contain("Fineract was written to while it was read"));
        foreach (var text in named)
        {
            Assert.That(Error.ToString(), Does.Contain(text));
        }

        Assert.That(Output.ToString(), Is.Empty);
        AssertNoFile();
    }
}
