using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Protection.Domain;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Primitives;
using static MyBank.Core.Interest.Tests.Support.Viewed;

namespace MyBank.Core.Interest.Tests;

/// <summary>
/// PE7 R2 and R5, by the protection rule <c>flat</c> of the tests: what a rule says of an account, the bounds that it is held to, whichever it is, and the view
/// of a customer.
/// </summary>
public sealed class SingleCustomerViewTests
{
    private static readonly FlatProtectionRule Flat = new();

    [TestCase("foreignCurrency", true)]
    [TestCase("a", true)]
    [TestCase("nzDcs2", true)]
    [TestCase("12345678901234567890", true)]
    [TestCase("123456789012345678901", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    [TestCase("foreign currency", false)]
    [TestCase("foreign-currency", false)]
    [TestCase("\u0101", false)]
    public void The_reason_of_an_account_that_is_not_protected_is_a_word_of_1_to_20_letters_and_digits(string? reason, bool isOne)
    {
        if (isOne)
        {
            Assert.That(new DepositOfAnAccount.NotProtected(reason!).Reason, Is.EqualTo(reason));
        }
        else
        {
            Assert.That(() => new DepositOfAnAccount.NotProtected(reason!), Throws.InstanceOf<ArgumentException>());
        }
    }

    [Test]
    public void The_amount_of_a_protected_deposit_is_its_principal_and_its_interest() =>
        Assert.That(new DepositOfAnAccount.Protected(MoneyOf("NZD 1825.00"), MoneyOf("NZD 1.64")).Amount, Is.EqualTo(MoneyOf("NZD 1826.64")));

    [Test]
    public void By_the_second_rule_an_account_in_USD_is_protected_with_no_interest_and_one_in_NZD_is_not()
    {
        var (dollars, others) = (Account("USD 300.00", "0.45"), Account("NZD 60000.00", "54"));

        var view = By(Flat, dollars, others);

        Assert.That(view.Accounts, Is.EqualTo(new[]
        {
            new AccountOfAView(dollars, new DepositOfAnAccount.Protected(MoneyOf("USD 300.00"), MoneyOf("USD 0.00"))),
            new AccountOfAView(others, new DepositOfAnAccount.NotProtected("notUsd")),
        }));
        Assert.That((view.Customer, view.CustomerKind, view.CustomerName), Is.EqualTo((Customer, CustomerKind.Person, Name)));
    }

    [Test]
    public void By_the_second_rule_a_customer_with_two_accounts_in_USD_and_one_in_NZD() =>
        Assert.That(Sums(By(Flat, Account("USD 300.00"), Account("USD 450.00"), Account("NZD 60000.00"))), Is.EqualTo("2: 750.00 USD = 500.00 USD + 250.00 USD"));

    [TestCase("USD 499.99", "1: 499.99 USD = 499.99 USD + 0.00 USD")]
    [TestCase("USD 500.00", "1: 500.00 USD = 500.00 USD + 0.00 USD")]
    [TestCase("USD 500.01", "1: 500.01 USD = 500.00 USD + 0.01 USD")]
    public void At_the_limit(string balance, string sums) => Assert.That(Sums(By(Flat, Account(balance))), Is.EqualTo(sums));

    [Test]
    public void What_a_customer_owes_on_one_account_is_not_set_off_against_another() =>
        Assert.That(Sums(By(Flat, Account("USD 400.00"), Account("USD -12.00"))), Is.EqualTo("2: 400.00 USD = 400.00 USD + 0.00 USD"));

    [Test]
    public void A_customer_with_nothing_that_is_protected_has_sums_of_zero_in_the_currency_of_the_scheme()
    {
        Assert.That(Sums(By(Flat, Account("NZD 60000.00"))), Is.EqualTo("0: 0.00 USD = 0.00 USD + 0.00 USD"));
        Assert.That(Sums(By(Flat)), Is.EqualTo("0: 0.00 USD = 0.00 USD + 0.00 USD"), "no account");
        Assert.That(By(Flat).Accounts, Is.Empty);
    }

    [Test]
    public void A_dormant_account_is_in_the_view_and_a_closed_one_that_is_given_to_it_throws()
    {
        Assert.That(Sums(By(Flat, Account("USD 300.00", state: AccountState.Dormant))), Is.EqualTo("1: 300.00 USD = 300.00 USD + 0.00 USD"));
        Assert.That(() => By(Flat, Account("USD 300.00"), Account("USD 0.00", state: AccountState.Closed)), Throws.ArgumentException);
    }

    /// <summary>The bounds of R2: each deposit is one that a rule may not give under a limit of NZD 500.00. The fault names the rule, and nothing of the account.</summary>
    [TestCase("USD 1.00", "USD 0.00", Description = "in another currency than the limit")]
    [TestCase("NZD 1.00", "USD 0.00", Description = "the interest in another currency")]
    [TestCase("NZD -0.01", "NZD 0.00", Description = "a principal below zero")]
    [TestCase("NZD 1.00", "NZD -0.01", Description = "an interest below zero")]
    public void A_rule_that_breaks_a_bound_is_a_fault(string principal, string interest)
    {
        var rule = new ProtectionRuleOfATest(MoneyOf("NZD 500.00"), new DepositOfAnAccount.Protected(MoneyOf(principal), MoneyOf(interest)));

        Assert.That(
            () => By(rule, Account("NZD 1825.00")),
            Throws.InvalidOperationException.With.Message.Contains("ofATest").And.Message.Not.Contains("1825").And.Message.Not.Contains("99-0001"));
    }

    [Test]
    public void A_rule_that_gives_zero_and_zero_keeps_the_bounds()
    {
        var rule = new ProtectionRuleOfATest(MoneyOf("NZD 500.00"), new DepositOfAnAccount.Protected(MoneyOf("NZD 0.00"), MoneyOf("NZD 0.00")));

        Assert.That(Sums(By(rule, Account("NZD 1825.00"))), Is.EqualTo("1: 0.00 NZD = 0.00 NZD + 0.00 NZD"));
    }
}
