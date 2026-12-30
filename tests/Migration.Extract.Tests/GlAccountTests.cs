using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R20: the GL accounts, each with the running balance of its latest journal entry.</summary>
public sealed class GlAccountTests : ExtractFixture
{
    [Test]
    public async Task A_GL_account_has_the_balance_of_its_latest_entry_and_its_date_and_one_with_no_entry_has_neither()
    {
        Fill();

        await IsMade();

        Assert.That(Lines("gl-accounts.jsonl"), Has.Length.EqualTo(16));
        Assert.That(Lines("gl-accounts.jsonl").Where(line => line.Contains("-NZD\"", StringComparison.Ordinal)), Is.EqualTo(new[]
        {
            Record("1010", "Settlement", "asset", "799.500000", "2026-11-20"),
            Record("1900", "Not used, asset", "asset"),
            Record("2010", "Customer deposits", "liability", "801.690000", "2026-12-01"),
            Record("2030", "Withholding tax payable", "liability", "0.470000", "2026-12-01"),
            Record("2900", "Not used, liability", "liability"),
            Record("4900", "Not used, income", "income"),
            Record("5010", "Interest expense", "expense", "2.660000", "2026-12-01"),
            Record("5900", "Not used, expense", "expense"),
        }));
    }

    [Test]
    public async Task The_latest_entry_is_the_one_that_is_latest_by_date_and_not_the_one_with_the_highest_id()
    {
        var bank = Fill();
        Bank.BusinessDate = SmallBank.Closed;
        bank[SmallBank.Used].Deposit(10m, new DateOnly(2026, 11, 2));
        Bank.BusinessDate = SmallBank.Open;
        Bank.RunJob();

        await IsMade();

        Assert.That(Lines("gl-accounts.jsonl"), Does.Contain(Record("1010", "Settlement", "asset", "809.500000", "2026-11-20")));
        Assert.That(Lines("gl-accounts.jsonl"), Does.Contain(Record("2010", "Customer deposits", "liability", "811.690000", "2026-12-01")));
    }

    [Test]
    public async Task When_the_job_has_not_run_since_the_latest_entry_the_extract_is_refused_and_each_GL_account_is_named()
    {
        var bank = Fill();
        Bank.BusinessDate = SmallBank.Closed;
        bank[SmallBank.Blocked].Deposit(10m);
        Bank.BusinessDate = SmallBank.Open;

        await IsRefused("the GL account 1010-USD", "the GL account 2010-USD", "2026-12-05 was not closed by an advance");
        Assert.That(Error.ToString(), Does.Not.Contain("NZD"));
    }

    [Test]
    public async Task A_GL_account_with_a_code_of_another_refuses_the_extract()
    {
        Fill();
        Bank.AddGlAccount("2010-NZD", "Another", MyBank.FineractStandIn.GlAccountType.Liability, id: 71);

        await IsRefused("GL accounts with the one glCode 2010-NZD, by Fineract's id: 3, 71");
    }

    private static string Record(string code, string name, string type, string? balance = null, string? date = null) =>
        $$"""{"glCode":"{{code}}-NZD","name":"{{name}} (NZD)","type":"accountType.{{type}}","usage":"accountUsage.detail","disabled":false,"manualEntriesAllowed":false,"runningBalance":{{Quoted(balance)}},"runningBalanceDate":{{Quoted(date)}}}""";

    private static string Quoted(string? text) => text is null ? "null" : $"\"{text}\"";
}
