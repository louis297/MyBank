using System.Reflection;
using System.Text.RegularExpressions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Protection.Domain;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Primitives;
using static MyBank.Core.Interest.Tests.Support.Viewed;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE7 R3 to R5: New Zealand's Depositor Compensation Scheme. Its figures were worked out by hand.</summary>
public sealed class DepositorCompensationSchemeTests
{
    private static readonly DepositorCompensationScheme Dcs = new();

    [Test]
    public void The_word_and_the_limit_of_the_rule() => Assert.That((Dcs.Word, Dcs.Limit), Is.EqualTo(("nzDcs", MoneyOf("NZD 100000.00"))));

    /// <summary>R3 and R4: the table "What counts of an account, by hand", and what is half a cent and just less.</summary>
    [TestCase("NZD 60000.00", "54.00000000", "NZD 60000.00", "NZD 54.00", "NZD 60054.00")]
    [TestCase("NZD 1825.00", "0.18250000", "NZD 1825.00", "NZD 0.18", "NZD 1825.18")]
    [TestCase("NZD 1825.00", "0.36500000", "NZD 1825.00", "NZD 0.37", "NZD 1825.37")]
    [TestCase("NZD 5.00", "0.00400000", "NZD 5.00", "NZD 0.00", "NZD 5.00")]
    [TestCase("NZD 5.00", "0.00499999", "NZD 5.00", "NZD 0.00", "NZD 5.00")]
    [TestCase("NZD 5.00", "0.00500000", "NZD 5.00", "NZD 0.01", "NZD 5.01")]
    [TestCase("NZD 5.00", "-0.00500000", "NZD 5.00", "NZD 0.00", "NZD 5.00")]
    [TestCase("NZD 0.00", "0.00000000", "NZD 0.00", "NZD 0.00", "NZD 0.00")]
    [TestCase("NZD 300.00", "-0.42000000", "NZD 300.00", "NZD 0.00", "NZD 300.00")]
    [TestCase("NZD -12.00", "0.00000000", "NZD 0.00", "NZD 0.00", "NZD 0.00")]
    [TestCase("NZD -12.00", "0.03000000", "NZD 0.00", "NZD 0.03", "NZD 0.03")]
    public void What_counts_of_an_account_in_NZD(string balance, string accrued, string principal, string interest, string amount)
    {
        var deposit = DepositOf(Account(balance, accrued));

        Assert.That(deposit, Is.EqualTo(new DepositOfAnAccount.Protected(MoneyOf(principal), MoneyOf(interest))));
        Assert.That(((DepositOfAnAccount.Protected)deposit).Amount, Is.EqualTo(MoneyOf(amount)));
    }

    /// <summary>R4: the rule names its mode of rounding itself, and it is that of an interest payment. From -0.03 to 0.03, by a thousandth of a cent.</summary>
    [Test]
    public void The_interest_that_counts_is_what_an_interest_payment_would_pay()
    {
        var nothing = MoneyOf("NZD 0.00");
        var accrued = Enumerable.Range(-3000, 6001).Select(at => UnroundedAmount.FromCalculation(at / 100_000m, nothing.Currency));

        Assert.That(
            accrued.Where(its => ((DepositOfAnAccount.Protected)Dcs.DepositOf(its.Currency, nothing, its)).Interest != (AccruedMoney.ToPay(its) ?? nothing)), Is.Empty);
    }

    [TestCase("USD 1000.00", "0.45")]
    [TestCase("USD 0.00", "0")]
    [TestCase("JPY 100000", "12.5")]
    [TestCase("KWD -1.234", "-0.1")]
    public void An_account_in_another_currency_is_not_protected_whatever_it_holds(string balance, string accrued) =>
        Assert.That(DepositOf(Account(balance, accrued)), Is.EqualTo(new DepositOfAnAccount.NotProtected("foreignCurrency")));

    /// <summary>R5: the table "The single customer view, by hand".</summary>
    [Test]
    public void The_five_customers_of_the_table()
    {
        Assert.That(Sums(By(Dcs, Account("NZD 60000.00", "54"), Account("NZD 45000.00", "40.5"))), Is.EqualTo("2: 105094.50 NZD = 100000.00 NZD + 5094.50 NZD"));
        Assert.That(Sums(By(Dcs, Account("NZD 1825.00", "1.6425"), Account("USD 1000.00", "0.45"))), Is.EqualTo("1: 1826.64 NZD = 1826.64 NZD + 0.00 NZD"));
        Assert.That(Sums(By(Dcs, Account("NZD 250000.00", "112.5"))), Is.EqualTo("1: 250112.50 NZD = 100000.00 NZD + 150112.50 NZD"));
        Assert.That(Sums(By(Dcs, Account("NZD 500.00", "0.45"), Account("NZD -12.00"))), Is.EqualTo("2: 500.45 NZD = 500.45 NZD + 0.00 NZD"));
        Assert.That(Sums(By(Dcs)), Is.EqualTo("0: 0.00 NZD = 0.00 NZD + 0.00 NZD"));
    }

    [TestCase("NZD 99999.99", "1: 99999.99 NZD = 99999.99 NZD + 0.00 NZD")]
    [TestCase("NZD 100000.00", "1: 100000.00 NZD = 100000.00 NZD + 0.00 NZD")]
    [TestCase("NZD 100000.01", "1: 100000.01 NZD = 100000.00 NZD + 0.01 NZD")]
    public void At_the_limit(string balance, string sums) => Assert.That(Sums(By(Dcs, Account(balance))), Is.EqualTo(sums));

    [Test]
    public void A_sum_is_of_what_was_rounded_for_each_account_and_never_the_rounding_of_a_sum() =>
        Assert.That(Sums(By(Dcs, Account("NZD 1.00", "0.005"), Account("NZD 1.00", "0.005"))), Is.EqualTo("2: 2.02 NZD = 2.02 NZD + 0.00 NZD"));

    [Test]
    public void A_customer_with_one_account_in_USD_has_no_protected_deposit() =>
        Assert.That(Sums(By(Dcs, Account("USD 1000.00", "0.45"))), Is.EqualTo("0: 0.00 NZD = 0.00 NZD + 0.00 NZD"));

    [Test]
    public void A_dormant_account_counts_as_an_open_one_does() =>
        Assert.That(Sums(By(Dcs, Account("NZD 1825.00", "1.6425", AccountState.Dormant))), Is.EqualTo("1: 1826.64 NZD = 1826.64 NZD + 0.00 NZD"));

    /// <summary>R2: no other code of the core names the scheme or its limit. The limit is looked for in what is code: not in a comment, and not in a text.</summary>
    [Test]
    public void Nothing_outside_the_namespace_of_protection_names_the_DCS_and_nothing_but_the_rule_holds_its_limit()
    {
        var elsewhere = typeof(DepositorCompensationScheme).Assembly.GetTypes().Where(type => type.Namespace?.StartsWith("MyBank.Core.Interest.Protection", StringComparison.Ordinal) != true);
        Assert.That(
            elsewhere.SelectMany(type => type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static).Select(its => its.Name).Append(type.Name))
                .Where(name => name.Contains("Dcs", StringComparison.OrdinalIgnoreCase) || name.Contains("CompensationScheme", StringComparison.OrdinalIgnoreCase)),
            Is.Empty);

        var folder = Path.Combine(RepositoryRoot.Find(), "src", "Core.Interest");
        var holds = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(file => File.ReadLines(file).Any(line => TheLimit().IsMatch(CommentOrText().Replace(line, string.Empty))))
            .Select(Path.GetFileName);
        Assert.That(holds, Is.EqualTo(new[] { $"{nameof(DepositorCompensationScheme)}.cs" }));
    }

    private static DepositOfAnAccount DepositOf(AccountToView account) => Dcs.DepositOf(account.Balance.Currency, account.Balance, account.Accrued);

    private static Regex TheLimit() => new(@"(?<![\w.])100_?000(\.0+)?m?(?![\w.])", RegexOptions.CultureInvariant);

    private static Regex CommentOrText() => new("//.*$|\"[^\"]*\"", RegexOptions.CultureInvariant);
}
