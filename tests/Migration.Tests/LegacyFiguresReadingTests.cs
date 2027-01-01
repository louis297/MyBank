using System.Security.Cryptography;
using MyBank.Core.Accounts.Domain;
using MyBank.Migration.Comparing;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>MG8 R23: the legacy figures are held to their form before they are compared.</summary>
public sealed class LegacyFiguresReadingTests
{
    private const string Account = "99-0001-0000037-000";

    private static readonly string Heading = $$"""{"form":1,"since":"2026-12-05","asAt":"2027-01-04","extract":"{{new string('e', 64)}}"}""";
    private static readonly string Paid = Line("""[{"date":"2026-12-20","interest":"0.5","tax":"0"},{"date":"2027-01-01","interest":"14.77","tax":"2.58"}]""");

    private string _file = null!;

    private static string Line(string payments, string account = Account, string state = "open", string balance = "5310.42") =>
        $$"""{"accountNumber":"{{account}}","currency":"NZD","state":"{{state}}","balance":"{{balance}}","onHold":"0","taxWithheldBefore":"0.93","payments":{{payments}}}""";

    [SetUp]
    public void NameAFile() => _file = Path.Combine(Path.GetTempPath(), $"mybank-figures-{Guid.NewGuid():N}.jsonl");

    [TearDown]
    public void RemoveIt() => File.Delete(_file);

    /// <summary>The figures of some lines, or the message of the refusal.</summary>
    private async Task<(LegacyFigures? Read, string Refusal)> Read(params string[] lines)
    {
        await File.WriteAllTextAsync(_file, string.Concat(lines.Select(line => line + "\n")));
        try
        {
            return (await new LegacyFiguresReading(NewZealandAccountNumberRule.OfTheNewCore).Read(_file, CancellationToken.None), string.Empty);
        }
        catch (RunRefused refused)
        {
            return (null, refused.Message);
        }
        catch (NotImplementedException)
        {
            return (null, string.Empty);
        }
    }

    [Test]
    public async Task The_heading_and_each_account_are_read()
    {
        var (read, refusal) = await Read(Heading, Paid, Line("[]", "99-0001-0000045-000", "closed", "0"), Line("[]", "99-0001-0000053-000", "notOpened", "0"));

        Assert.That(read, Is.Not.Null, refusal);
        Assert.That(
            (read!.Since, read.AsAt, read.Sha256),
            Is.EqualTo((BusinessDate.Of(2026, 12, 5), BusinessDate.Of(2027, 1, 4), Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(_file))))));
        var account = read.Accounts[AccountNumber.Of(Account)];
        Assert.That((account.Currency.Code, account.Side.State, account.Side.Balance, account.Side.OnHold, account.Side.TaxWithheldBefore), Is.EqualTo(("NZD", LegacyState.Open, 5310.42m, 0m, 0.93m)));
        Assert.That(account.Side.Payments, Is.EqualTo(new[] { new PaymentOnADate(BusinessDate.Of(2026, 12, 20), 0.5m, 0m), new PaymentOnADate(BusinessDate.Of(2027, 1, 1), 14.77m, 2.58m) }));
        Assert.That(read.Accounts.Values.Select(its => its.Side.State), Is.EquivalentTo(new[] { LegacyState.Open, LegacyState.Closed, LegacyState.NotOpened }));
    }

    private static IEnumerable<TestCaseData<string[], string>> Wrong() =>
    [
        Of("nothing", [], "line 1"),
        Of("another form", [Heading.Replace("\"form\":1", "\"form\":2", StringComparison.Ordinal)], "line 1, form"),
        Of("no heading", [Paid], "line 1, form"),
        Of("a member out of its place", [Heading, Paid.Replace("\"currency\":\"NZD\",", string.Empty, StringComparison.Ordinal)], "line 2, currency"),
        Of("a member too many", [Heading, Paid.Replace("]}", "],\"more\":1}", StringComparison.Ordinal)], "line 2, payments"),
        Of("another state", [Heading, Line("[]", state: "dormant")], "line 2, state"),
        Of("no account number", [Heading, Line("[]", "99-0001-0000038-000")], "line 2, accountNumber"),
        Of("an amount in another form", [Heading, Line("[]", balance: "10.50")], "line 2, balance"),
        Of("an account twice", [Heading, Paid, Paid], "line 3, accountNumber"),
        Of("a payment on the day before the run", [Heading, Line("""[{"date":"2026-12-05","interest":"1","tax":"0"}]""")], "line 2, payments"),
        Of("a payment after the last date", [Heading, Line("""[{"date":"2027-01-05","interest":"1","tax":"0"}]""")], "line 2, payments"),
        Of("two payments on a date", [Heading, Line("""[{"date":"2027-01-01","interest":"1","tax":"0"},{"date":"2027-01-01","interest":"1","tax":"0"}]""")], "line 2, payments"),
    ];

    private static TestCaseData<string[], string> Of(string name, string[] lines, string named) => new TestCaseData<string[], string>(lines, named).SetArgDisplayNames(name);

    [TestCaseSource(nameof(Wrong))]
    public async Task What_is_not_as_the_form_says_is_refused_by_its_line_and_its_member(string[] lines, string named)
    {
        var (_, refusal) = await Read(lines);

        Assert.That(refusal, Does.StartWith("The legacy figures are refused. ").And.Contain(named));
        Assert.That(refusal, Does.Not.Contain("5310.42"));
    }

    [Test]
    public async Task A_file_that_is_not_there_is_refused()
    {
        var refusal = string.Empty;
        try
        {
            await new LegacyFiguresReading(NewZealandAccountNumberRule.OfTheNewCore).Read(_file, CancellationToken.None);
        }
        catch (RunRefused refused)
        {
            refusal = refused.Message;
        }
        catch (NotImplementedException)
        {
            // Nothing is built yet: the assertion below says so.
        }

        Assert.That(refusal, Does.Contain($"There is no file {_file}"));
    }
}
