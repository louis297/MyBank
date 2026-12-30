using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R9: the date an extract is as at, the business date that Fineract closed last.</summary>
public sealed class AsAtTests : ExtractFixture
{
    [Test]
    public async Task The_journal_is_looked_into_from_the_day_after_the_close_of_business_date()
    {
        Fill();

        await Extract();

        Assert.That(Bank.Requests.Select(request => request.PathAndQuery), Does.Contain("/journalentries?fromDate=2026-12-06&dateFormat=yyyy-MM-dd&locale=en&limit=1"));
    }

    [Test]
    public async Task A_Fineract_with_no_business_date_is_refused()
    {
        Fill();
        Bank.BusinessDate = null;

        await IsRefusedAtOnce("COB_DATE");
    }

    [Test]
    public async Task An_answer_with_no_close_of_business_date_is_refused()
    {
        Bank.AnswerNextWith(200, """[{"description":"Business Date","type":"BUSINESS_DATE","date":[2026,12,6]}]""");

        await IsRefusedAtOnce("COB_DATE");
    }

    [TestCase("2026-12-08", """{"type":"BUSINESS_DATE","date":[2026,12,8]},""")]
    [TestCase("2026-12-05", """{"type":"BUSINESS_DATE","date":[2026,12,5]},""")]
    [TestCase("not set", "")]
    public async Task A_business_date_that_is_not_the_day_after_it_is_refused_and_both_are_named(string named, string business)
    {
        Bank.AnswerNextWith(200, $$"""[{{business}}{"type":"COB_DATE","date":[2026,12,5]}]""");

        await IsRefusedAtOnce("2026-12-05", named);
    }

    private async Task IsRefusedAtOnce(params string[] named)
    {
        Assert.That(await Extract(), Is.EqualTo(1));
        foreach (var text in named)
        {
            Assert.That(Error.ToString(), Does.Contain(text));
        }

        Assert.That(Bank.Requests, Has.Count.EqualTo(1), "nothing more is read");
        AssertNoFile();
    }
}
