using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL7 R10, R12 and R14: the domain code of an account posting, with no database.</summary>
public sealed class AccountPostingRulesTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");
    private static readonly GlAccountNumber Cash = GlAccountNumber.Of("1010-NZD");

    private static readonly PostingAccount First = new(AccountId.Of(1), AccountNumber.Of("99-0001-0500007-000"), Nzd, GlAccountNumber.Of("2010-NZD"));
    private static readonly PostingAccount Second = new(AccountId.Of(2), AccountNumber.Of("99-0001-0500015-000"), Nzd, GlAccountNumber.Of("2020-NZD"));

    private static Money NzdOf(decimal amount) => Money.Of(amount, Nzd);

    private static AccountBalance Balance(decimal kept, long last = 0) => AccountBalance.Of(NzdOf(kept), last);

    private static Dictionary<AccountNumber, FoundAccount> Found(params (PostingAccount Account, AccountBalance Balance)[] accounts) =>
        accounts.ToDictionary(its => its.Account.Number, its => new FoundAccount(its.Account, its.Balance));

    [Test]
    public void A_credit_is_a_debit_of_the_other_side_and_then_a_credit_of_the_GL_account_of_the_account()
    {
        var lines = AccountPosting.Credit(First.Number, NzdOf(500m), Cash).Lines(Found((First, Balance(0m, 5))));

        Assert.That(lines, Is.EqualTo(new[]
        {
            PostingLine.Of(Cash, Side.Debit, NzdOf(500m)),
            PostingLine.Of(First.GlAccount, Side.Credit, NzdOf(500m), First.Id, LineNumber.Of(6)),
        }));
    }

    [TestCase("0.00")]
    [TestCase("-1.00")]
    public void Money_that_is_not_above_zero_is_a_mistake_of_the_caller(string amount)
    {
        Assert.That(Money.TryRead(amount, Nzd, out var money), Is.True);

        Assert.That(() => AccountPosting.Credit(First.Number, money!, Cash), Throws.ArgumentException);
    }

    [Test]
    public void The_lines_that_name_an_account_take_the_numbers_after_its_last_by_their_places()
    {
        Assert.That(Numbers(Balance(0m, 0), null, First.Id), Is.EqualTo(new[] { (2, 1L) }));
        Assert.That(Numbers(Balance(0m, 5), First.Id, null, First.Id, Second.Id), Is.EqualTo(new[] { (1, 6L), (3, 7L) }));
        Assert.That(Numbers(Balance(0m, 5), Second.Id, null), Is.Empty);

        static IEnumerable<(int, long)> Numbers(AccountBalance balance, params AccountId?[] named) =>
            balance.NextLineNumbers(First.Id, named).OrderBy(pair => pair.Key).Select(pair => (pair.Key, pair.Value.Value));
    }

    [Test]
    public void The_balance_after_a_posting_is_raised_by_the_credits_and_lowered_by_the_debits_of_the_account()
    {
        Assert.That(Balance(100m, 1).After(First.Id, [Line(Side.Credit, 50m, 2)]), Is.EqualTo(Balance(150m, 2)));
        Assert.That(Balance(100m, 1).After(First.Id, [Line(Side.Debit, 150m, 2)]), Is.EqualTo(Balance(-50m, 2)));
        Assert.That(Balance(100m, 5).After(First.Id, [Line(Side.Credit, 30m, 6), Line(Side.Debit, 30m, 7)]), Is.EqualTo(Balance(100m, 7)));
        Assert.That(
            Balance(100m, 1).After(First.Id, [PostingLine.Of(Cash, Side.Debit, NzdOf(50m)), PostingLine.Of(Second.GlAccount, Side.Credit, NzdOf(50m), Second.Id, LineNumber.Of(9))]),
            Is.EqualTo(Balance(100m, 1)),
            "no line names the account");

        static PostingLine Line(Side side, decimal amount, long number) => PostingLine.Of(First.GlAccount, side, NzdOf(amount), First.Id, LineNumber.Of(number));
    }

    [Test]
    public void The_first_reason_to_refuse_a_credit_is_an_account_that_is_not_there_and_then_its_currency()
    {
        var inUsd = AccountPosting.Credit(First.Number, Money.Of(1m, Usd), Cash);

        Assert.That(inUsd.ReasonToRefuse(Found()), Is.EqualTo(new AccountPostingRefusal.UnknownAccount(First.Number)));
        Assert.That(inUsd.ReasonToRefuse(Found((First, Balance(0m)))), Is.EqualTo(new AccountPostingRefusal.WrongCurrency(First.Number, Nzd)));
        Assert.That(AccountPosting.Credit(First.Number, NzdOf(1m), Cash).ReasonToRefuse(Found((First, Balance(-5m)))), Is.Null, "a credit is not checked against a balance");
    }

    private static IEnumerable<TestCaseData> Words()
    {
        yield return new TestCaseData(new AccountPostingRefusal.UnknownAccount(First.Number), "unknownAccount");
        yield return new TestCaseData(new AccountPostingRefusal.WrongCurrency(First.Number, Nzd), "wrongCurrency");
    }

    [TestCaseSource(nameof(Words))]
    public void A_reason_is_written_as_its_word(AccountPostingRefusal reason, string word) => Assert.That(reason.Word, Is.EqualTo(word));
}
