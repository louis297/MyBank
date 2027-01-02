using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using MyBank.Migration.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>
/// MG8 R23, R27 and R28: the verb <c>compare</c> and the parallel run report. The new core took the small package on as at 2026-12-30 and went through a run to
/// 2027-01-02. The legacy figures are made from what that core holds, so the two agree until a test changes a figure of the legacy bank.
/// </summary>
public sealed class CompareTests : ForwardFixture
{
    private const string NotTakenOn = "99-0001-0000061-004";

    private readonly Dictionary<string, JsonObject> _accounts = [];
    private string _since = AsAt;
    private string _asAt = "2027-01-02";

    private string Figures => Path.Combine(Place, "legacy-figures.jsonl");

    private string RunReport => Path.Combine(Place, "parallel-run.txt");

    private Task<int> Compare(string? file = null) => Run("compare", Folder, Plans, Figures, file ?? RunReport);

    /// <summary>A run in which one account leaves by <c>AD1</c>, one by <c>AD2</c>, and business is booked on three dates.</summary>
    private async Task GoThroughARun()
    {
        await TakeOn();
        Plan(First, $"deposit {SmallPackage.Used} 10.00 NZD", $"deposit {NotTakenOn} 99.00 NZD", $"undo {SmallPackage.Dollars} GEN-20261203-00001", "tax-number C000389 19615847");
        Plan(NewYear, $"close-paid {SmallPackage.OfTheExempt}", $"withdrawal {SmallPackage.RoundsDown} 7.00 NZD");
        Plan(Last, $"deposit {SmallPackage.Used} 40.00 NZD");
        Assert.That(await Forward(), Is.Zero, Error);
        Variables.Remove("Migration__SettlementAccounts__NZD");
        Variables.Remove("Migration__SettlementAccounts__USD");
        await ReadTheCore();
    }

    /// <summary>Reads what the core holds of each account, in the form of the legacy figures.</summary>
    private async Task ReadTheCore()
    {
        foreach (var row in await Rows("""
            SELECT CONCAT(a.AccountNumber, '|', a.Currency, '|', b.AccountState, '|', b.KeptBalance, '|', b.AmountOnHold, '|', p.BusinessDate, '|', p.Amount, '|', w.Amount)
            FROM core.Account a JOIN core.AccountBalance b ON b.AccountId = a.AccountId
                LEFT JOIN core.InterestPayment p ON p.AccountId = a.AccountId LEFT JOIN core.Withholding w ON w.InterestPaymentId = p.InterestPaymentId
            ORDER BY a.AccountNumber, p.BusinessDate
            """))
        {
            var fields = row.Split('|');
            if (!_accounts.TryGetValue(fields[0], out var account))
            {
                account = new JsonObject
                {
                    ["accountNumber"] = fields[0],
                    ["currency"] = fields[1],
                    ["state"] = fields[2] == "closed" ? "closed" : "open",
                    ["balance"] = Plain(fields[3]),
                    ["onHold"] = Plain(fields[4]),
                    ["taxWithheldBefore"] = "0",
                    ["payments"] = new JsonArray(),
                };
                _accounts.Add(fields[0], account);
            }

            if (fields[5].Length > 0)
            {
                account["payments"]!.AsArray().Add(new JsonObject { ["date"] = fields[5], ["interest"] = Plain(fields[6]), ["tax"] = Plain(fields[7].Length == 0 ? "0" : fields[7]) });
            }
        }
    }

    private static string Plain(string amount) => decimal.Parse(amount, CultureInfo.InvariantCulture).ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>Adds to an amount of an account, or of its payment on the payment date.</summary>
    private void Add(string account, string member, decimal amount)
    {
        var its = member is "interest" or "tax" ? _accounts[account]["payments"]!.AsArray().Single(payment => (string?)payment!["date"] == "2027-01-01")!.AsObject() : _accounts[account];
        its[member] = (decimal.Parse((string)its[member]!, CultureInfo.InvariantCulture) + amount).ToString("0.####", CultureInfo.InvariantCulture);
    }

    private void WriteFigures() => File.WriteAllText(
        Figures,
        string.Concat(
            _accounts.OrderBy(account => account.Key, StringComparer.Ordinal).Select(account => account.Value.ToJsonString())
                .Prepend($$"""{"form":1,"since":"{{_since}}","asAt":"{{_asAt}}","extract":"{{new string('e', 64)}}"}""")
                .Select(line => $"{line}\n")));

    private static string Sha256(string file) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));

    private async Task IsRefused(string named, string? file = null)
    {
        WriteFigures();
        Assert.That(await Compare(file), Is.EqualTo(1));
        Assert.That(ErrorLines, Has.Length.EqualTo(2), Error);
        Assert.That(ErrorLines[0], Does.Contain(named));
        Assert.That(ErrorLines[1], Is.EqualTo("No parallel run report was written."));
        Assert.That(RunReport, Does.Not.Exist);
    }

    /// <summary>
    /// Every kind of line, and everything that refuses a comparison: the same core serves them all, because a comparison writes nothing to it.
    /// </summary>
    [Test]
    public async Task The_report_says_every_figure_rule_and_account_and_the_same_files_give_the_same_bytes()
    {
        await GoThroughARun();
        Add(SmallPackage.FrozenForDebits, "interest", 0.01m);
        Add(SmallPackage.FrozenForDebits, "balance", 0.01m);
        Add(SmallPackage.Dollars, "balance", 77m);
        _accounts[NotTakenOn] = _accounts[SmallPackage.Used].DeepClone().AsObject();
        _accounts[NotTakenOn]["accountNumber"] = NotTakenOn;
        WriteFigures();

        var exit = await Compare();

        Assert.That(exit, Is.Zero, Error + Output);
        var report = await File.ReadAllTextAsync(RunReport);
        Assert.That(report.Split('\n'), Is.EqualTo(new[]
        {
            "parallel-run 1",
            $"package {WrittenPackage.NameOf(Folder)}",
            $"legacy-figures {Sha256(Figures)}",
            "dates 2026-12-31 2027-01-02 2027-01-01",
            "accounts 10 8 2 1",
            "steps 4 3",
            "rule AD1 1 1 -",
            "rule AD2 1 1 -",
            "rule AD3 0 0 0",
            "rule AD4 1 0 0",
            "rule AD5 0 0 0",
            "rule AD6 8 1 0.01",
            "rule AD7 5 0 0",
            "rule AD8 0 0 -",
            $"left-out AD1 {SmallPackage.Dollars} 2026-12-31 {Reference(First, 3)}",
            $"left-out AD2 {SmallPackage.OfTheExempt} 2027-01-01 {Reference(NewYear, 1)}",
            "figure state 8 0 0",
            "figure on-hold 8 0 0",
            "figure interest 7 1 0",
            "figure tax 8 0 0",
            "figure balance 7 1 0",
            "core subledger agrees",
            "core interest agrees",
            "core tax NZD 2026-12 agrees",
            "core tax NZD 2027-01 agrees",
            "core tax USD 2026-12 agrees",
            "core tax USD 2027-01 agrees",
            "result passes",
            string.Empty,
        }));
        Assert.That(OutputLines[^1], Is.EqualTo("result passes"));

        // The same files and the same core give the same bytes.
        var again = Path.Combine(Place, "again.txt");
        Assert.That(await Compare(again), Is.Zero, Error);
        Assert.That(await File.ReadAllBytesAsync(again), Is.EqualTo(await File.ReadAllBytesAsync(RunReport)));
        foreach (var held in new[] { "David", "White", "49091850", "19615847" })
        {
            Assert.That(report + Output, Does.Not.Contain(held));
        }

        // A file that exists is refused, and one in a folder that may hold none.
        Assert.That(await Compare(), Is.EqualTo(1));
        Assert.That(Error, Does.Contain("exists").And.Contain("parallel run report"));
        Assert.That(await Compare(Path.Combine(Folder, "parallel-run.txt")), Is.EqualTo(1));
        Assert.That(Error, Does.Contain("folder of a package"));
        File.Delete(RunReport);

        // One balance that no interest explains, and what is on hold.
        Add(SmallPackage.Used, "balance", 5m);
        Add(SmallPackage.Used, "onHold", -35.50m);
        WriteFigures();
        Assert.That(await Compare(), Is.EqualTo(3), Error);
        var failed = await File.ReadAllLinesAsync(RunReport);
        Assert.That(
            failed.Where(line => line.StartsWith("different ", StringComparison.Ordinal)),
            Is.EqualTo(new[] { $"different {SmallPackage.Used} on-hold - 35.5 0 0 0", $"different {SmallPackage.Used} balance - {BalanceOfUsed(-5m)} {BalanceOfUsed(0)} 0 0" }));
        Assert.That(failed, Does.Contain("figure balance 6 1 1").And.Contain("figure on-hold 7 0 1"));
        Assert.That(failed[^1], Is.EqualTo("result fails"));
        File.Delete(RunReport);

        // Legacy figures of another run.
        _since = "2026-12-29";
        await IsRefused("2026-12-29");
        (_since, _asAt) = (AsAt, "2027-01-03");
        await IsRefused("2027-01-03");
        _asAt = "2027-01-02";
        _accounts.Remove(SmallPackage.Frozen, out var frozen);
        await IsRefused(SmallPackage.Frozen);
        frozen!["currency"] = "NZD";
        _accounts.Add(SmallPackage.Frozen, frozen);
        await IsRefused(SmallPackage.Frozen);
        frozen["currency"] = "USD";

        // A date that is not in the run is closed.
        await Database.MoveTheBusinessDateOn(1);
        await IsRefused("business-date: that of the core is 2027-01-04");
    }

    private string BalanceOfUsed(decimal more) =>
        (decimal.Parse((string)_accounts[SmallPackage.Used]["balance"]!, CultureInfo.InvariantCulture) + more).ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>
    /// The accounts in USD become dormant after 56 days: one that is unused since 2026-11-01, and one since 2026-11-03 that gets a deposit on the first date, before it
    /// is closed. The third, since 2026-12-01, is not due.
    /// </summary>
    [Test]
    public async Task An_account_that_became_dormant_has_to_be_due_by_the_period_of_its_product()
    {
        await TakeOn(core: its => its.Products["SUSD"] = its.Products["SUSD"] with { DormancyDays = 56 });
        Plan(First, $"deposit {SmallPackage.Dollars} 10.00 USD");
        Assert.That(await Forward(), Is.Zero, Error);
        Variables.Remove("Migration__SettlementAccounts__NZD");
        Variables.Remove("Migration__SettlementAccounts__USD");
        await ReadTheCore();
        WriteFigures();

        Assert.That(await Compare(), Is.Zero, Error + Output);
        Assert.That(await File.ReadAllLinesAsync(RunReport), Does.Contain("rule AD8 1 1 -").And.Contain("figure state 9 1 0"));
        File.Delete(RunReport);

        WroteWrongRows = true;
        await Rows($"UPDATE b SET AccountState = N'dormant' FROM core.AccountBalance b JOIN core.Account a ON a.AccountId = b.AccountId WHERE a.AccountNumber = N'{SmallPackage.Dollars}'");
        Assert.That(await Compare(), Is.EqualTo(3), Error);
        Assert.That(await File.ReadAllLinesAsync(RunReport), Does.Contain($"different {SmallPackage.Dollars} state - dormant open open -").And.Contain("rule AD8 1 1 -"));
    }

    private const decimal RateOfACorporateAccount = 1.825m;

    /// <summary>The account of the company is under a product for which the package names no rate, and brought nothing that it had earned.</summary>
    private static void PutTheCompanyUnderACorporateProduct(WrittenPackage package)
    {
        package.AddProduct("CNZD", "NZD", null);
        package.Account(SmallPackage.OfACompany)["productCode"] = "CNZD";
        package.Account(SmallPackage.OfACompany)["openingAccruedInterest"] = "0";
    }

    /// <summary>120,000.50 and a deposit of 79,999.50 on 2026-12-31 earn 10.00 on the one day before the payment date, and 28% of it is withheld.</summary>
    [Test]
    public async Task An_account_that_only_the_new_core_pays_is_held_to_its_balance_and_the_rate_of_its_product()
    {
        await TakeOn(PutTheCompanyUnderACorporateProduct, its => its.Products["CNZD"] = new ProductToOpen("NZD", (0m, RateOfACorporateAccount)));
        Plan(First, $"deposit {SmallPackage.OfACompany} 79999.50 NZD");
        Assert.That(await Forward(), Is.Zero, Error);
        Variables.Remove("Migration__SettlementAccounts__NZD");
        Variables.Remove("Migration__SettlementAccounts__USD");
        await ReadTheCore();
        _accounts[SmallPackage.OfACompany]["payments"] = new JsonArray();
        Add(SmallPackage.OfACompany, "balance", -7.20m);
        WriteFigures();

        Assert.That(await Compare(), Is.Zero, Error + Output);
        Assert.That(await File.ReadAllLinesAsync(RunReport), Does.Contain("rule AD3 1 1 10"));
        File.Delete(RunReport);

        // The plans say that the run has no such deposit, and the legacy bank has none either: the core paid on what it should not hold.
        Plan(First);
        Assert.That(await Compare(), Is.EqualTo(3), Error);
        Assert.That(await File.ReadAllLinesAsync(RunReport), Does.Contain($"different {SmallPackage.OfACompany} interest 2027-01-01 10 0 6.000025 0.005001"));
    }

    [Test]
    public async Task A_corporate_product_that_pays_by_tiers_is_refused()
    {
        await TakeOn(PutTheCompanyUnderACorporateProduct, its => its.Products["CNZD"] = new ProductToOpen("NZD", (0m, 1m), (1_000m, RateOfACorporateAccount)));
        Assert.That(await Forward(), Is.Zero, Error);
        Variables.Remove("Migration__SettlementAccounts__NZD");
        Variables.Remove("Migration__SettlementAccounts__USD");
        await ReadTheCore();

        await IsRefused("product CNZD");
    }

    [Test]
    public async Task Before_the_last_date_is_closed_nothing_is_compared_and_afterwards_the_cores_own_books_count()
    {
        await GoThroughARun();
        WroteWrongRows = true;
        await Rows($"UPDATE b SET KeptBalance = KeptBalance + 1 FROM core.AccountBalance b JOIN core.Account a ON a.AccountId = b.AccountId WHERE a.AccountNumber = N'{SmallPackage.OfACompany}'");
        Add(SmallPackage.OfACompany, "balance", 1m);
        WriteFigures();

        Assert.That(await Compare(), Is.EqualTo(3), Error);

        var report = await File.ReadAllLinesAsync(RunReport);
        Assert.That(report, Does.Contain("figure balance 8 0 0").And.Contain("core subledger differs 1").And.Contain("core interest agrees"));
        Assert.That(report[^1], Is.EqualTo("result fails"), "every account is equal, and the core's own books are not");
        File.Delete(RunReport);

        // The plans say that the run has one date more, which is not closed yet.
        Plan(BusinessDate.Of(2027, 1, 3));
        _asAt = "2027-01-03";
        await IsRefused("business-date: that of the core is 2027-01-03");
    }

    [Test]
    public async Task It_is_named_no_GL_account_and_needs_the_other_settings()
    {
        Variables["ConnectionStrings__Core"] = "Server=tcp:nowhere.invalid,1433;Database=MyBank;User ID=mybank_core;Password=NotARealPassword1";
        Variables["Migration__SettlementAccounts__NZD"] = "no number";
        Variables["Migration__TransitAccounts__NZD"] = "no number";
        Variables.Remove("Bank__TimeZone");

        Assert.That(await Compare(), Is.EqualTo(2), Error);

        Assert.That(ErrorLines, Has.Length.EqualTo(1).And.All.StartsWith("Bank__TimeZone"));
    }
}
