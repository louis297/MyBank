using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL7 R10, R12 and R14, CL4 R9 and R12, and CL5 R7: the domain code of an account posting, with no database.</summary>
public sealed class AccountPostingRulesTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");
    private static readonly GlAccountNumber Cash = GlAccountNumber.Of("1010-NZD");

    private static readonly PostingAccount First = new(AccountId.Of(1), AccountNumber.Of("99-0001-0500007-000"), Nzd, GlAccountNumber.Of("2010-NZD"), BusinessDate.Of(2027, 3, 2));
    private static readonly PostingAccount Second = new(AccountId.Of(2), AccountNumber.Of("99-0001-0500015-000"), Nzd, GlAccountNumber.Of("2020-NZD"), BusinessDate.Of(2027, 3, 4));

    private static Money NzdOf(decimal amount) => Money.Of(amount, Nzd);

    private static AccountBalance Balance(decimal kept, long last = 0) => AccountBalance.Of(NzdOf(kept), last, First.OpenedOn);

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

    [Test]
    public void A_debit_is_a_debit_of_the_GL_account_of_the_account_and_then_a_credit_of_the_other_side()
    {
        var lines = AccountPosting.Debit(First.Number, NzdOf(500m), Cash).Lines(Found((First, Balance(900m, 5))));

        Assert.That(lines, Is.EqualTo(new[]
        {
            PostingLine.Of(First.GlAccount, Side.Debit, NzdOf(500m), First.Id, LineNumber.Of(6)),
            PostingLine.Of(Cash, Side.Credit, NzdOf(500m)),
        }));
    }

    [Test]
    public void A_transfer_is_a_debit_that_names_the_first_account_and_then_a_credit_that_names_the_second()
    {
        var lines = AccountPosting.Transfer(First.Number, Second.Number, NzdOf(500m)).Lines(Found((First, Balance(900m, 5)), (Second, Balance(0m))));

        Assert.That(lines, Is.EqualTo(new[]
        {
            PostingLine.Of(First.GlAccount, Side.Debit, NzdOf(500m), First.Id, LineNumber.Of(6)),
            PostingLine.Of(Second.GlAccount, Side.Credit, NzdOf(500m), Second.Id, LineNumber.Of(1)),
        }));
    }

    [TestCase("0.00")]
    [TestCase("-1.00")]
    public void Money_that_is_not_above_zero_is_a_mistake_of_the_caller(string amount)
    {
        Assert.That(Money.TryRead(amount, Nzd, out var money), Is.True);

        Assert.That(() => AccountPosting.Credit(First.Number, money!, Cash), Throws.ArgumentException);
        Assert.That(() => AccountPosting.Debit(First.Number, money!, Cash), Throws.ArgumentException);
        Assert.That(() => AccountPosting.Transfer(First.Number, Second.Number, money!), Throws.ArgumentException);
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

    [TestCase(100, "100.00", true)]
    [TestCase(100, "99.99", true)]
    [TestCase(100, "100.01", false)]
    [TestCase(0, "0.01", false)]
    [TestCase(-5, "0.01", false)]
    public void A_debit_is_covered_when_it_is_no_more_than_the_available_balance(int available, string debit, bool isCovered)
    {
        Assert.That(Money.TryRead(debit, Nzd, out var money), Is.True);

        Assert.That(Balance(available).Covers(money!), Is.EqualTo(isCovered));
    }

    [Test]
    public void The_reasons_to_refuse_a_transfer_are_looked_for_in_their_order()
    {
        var inUsd = AccountPosting.Transfer(First.Number, Second.Number, Money.Of(200m, Usd));
        var toItself = AccountPosting.Transfer(First.Number, First.Number, Money.Of(200m, Usd));
        var dollars = Second with { Currency = Usd };

        Assert.That(inUsd.ReasonToRefuse(Found()), Is.EqualTo(new AccountPostingRefusal.UnknownAccount(First.Number)));
        Assert.That(toItself.ReasonToRefuse(Found()), Is.EqualTo(new AccountPostingRefusal.UnknownAccount(First.Number)));
        Assert.That(inUsd.ReasonToRefuse(Found((First, Balance(100m)))), Is.EqualTo(new AccountPostingRefusal.UnknownAccount(Second.Number)));
        Assert.That(toItself.ReasonToRefuse(Found((First, Balance(100m)))), Is.EqualTo(new AccountPostingRefusal.SameAccount()));
        Assert.That(inUsd.ReasonToRefuse(Found((First, Balance(100m)), (Second, Balance(0m)))), Is.EqualTo(new AccountPostingRefusal.WrongCurrency(First.Number, Nzd)));
        var tooMuch = AccountPosting.Transfer(First.Number, Second.Number, NzdOf(100.01m));
        Assert.That(
            tooMuch.ReasonToRefuse(Found((First, Balance(100m)), (dollars, AccountBalance.OfANewAccount(Usd, First.OpenedOn)))),
            Is.EqualTo(new AccountPostingRefusal.WrongCurrency(Second.Number, Usd)));
        Assert.That(tooMuch.ReasonToRefuse(Found((First, Balance(100m)), (Second, Balance(0m)))), Is.EqualTo(new AccountPostingRefusal.InsufficientFunds(NzdOf(100m))));
        Assert.That(AccountPosting.Transfer(First.Number, Second.Number, NzdOf(100m)).ReasonToRefuse(Found((First, Balance(100m)), (Second, Balance(-5m)))), Is.Null);
    }

    [Test]
    public void The_reasons_to_refuse_a_debit_are_looked_for_in_their_order()
    {
        var inUsd = AccountPosting.Debit(First.Number, Money.Of(200m, Usd), Cash);

        Assert.That(inUsd.ReasonToRefuse(Found()), Is.EqualTo(new AccountPostingRefusal.UnknownAccount(First.Number)));
        Assert.That(inUsd.ReasonToRefuse(Found((First, Balance(100m)))), Is.EqualTo(new AccountPostingRefusal.WrongCurrency(First.Number, Nzd)));
        Assert.That(AccountPosting.Debit(First.Number, NzdOf(1m), Cash).ReasonToRefuse(Found((First, Balance(-5m)))), Is.EqualTo(new AccountPostingRefusal.InsufficientFunds(NzdOf(-5m))));
        Assert.That(AccountPosting.Debit(First.Number, NzdOf(100m), Cash).ReasonToRefuse(Found((First, Balance(100m)))), Is.Null);
    }

    [Test]
    public void A_value_date_before_the_opening_date_is_a_reason_after_the_currency_and_before_the_money()
    {
        var both = AccountPosting.Transfer(First.Number, Second.Number, NzdOf(200m)) with { ValueDate = BusinessDate.Of(2027, 3, 1) };
        var toItself = AccountPosting.Transfer(First.Number, First.Number, NzdOf(200m)) with { ValueDate = both.ValueDate };
        var found = Found((First, Balance(100m)), (Second, Balance(0m)));

        Assert.That(both.ReasonToRefuse(Found((First, Balance(100m)))), Is.EqualTo(new AccountPostingRefusal.UnknownAccount(Second.Number)));
        Assert.That(toItself.ReasonToRefuse(found), Is.EqualTo(new AccountPostingRefusal.SameAccount()));
        Assert.That(
            both.ReasonToRefuse(Found((First with { Currency = Usd }, AccountBalance.OfANewAccount(Usd, First.OpenedOn)), (Second, Balance(0m)))),
            Is.EqualTo(new AccountPostingRefusal.WrongCurrency(First.Number, Usd)));
        Assert.That(
            both.ReasonToRefuse(Found((First, Balance(100m)), (Second with { Currency = Usd }, AccountBalance.OfANewAccount(Usd, First.OpenedOn)))),
            Is.EqualTo(new AccountPostingRefusal.WrongCurrency(Second.Number, Usd)));
        Assert.That(both.ReasonToRefuse(found), Is.EqualTo(new AccountPostingRefusal.ValueDateBeforeOpening(First.Number, First.OpenedOn)));
        Assert.That(
            (both with { ValueDate = First.OpenedOn }).ReasonToRefuse(found),
            Is.EqualTo(new AccountPostingRefusal.ValueDateBeforeOpening(Second.Number, Second.OpenedOn)));
        Assert.That(
            (both with { ValueDate = Second.OpenedOn }).ReasonToRefuse(found),
            Is.EqualTo(new AccountPostingRefusal.InsufficientFunds(NzdOf(100m))),
            "a value date that is the opening date is taken");
        Assert.That((both with { ValueDate = null }).ReasonToRefuse(found), Is.EqualTo(new AccountPostingRefusal.InsufficientFunds(NzdOf(100m))));
    }

    [Test]
    public void A_frozen_account_is_a_reason_when_its_freeze_stands_in_the_way_of_the_money()
    {
        var transfer = AccountPosting.Transfer(First.Number, Second.Number, NzdOf(10m));
        var credit = AccountPosting.Credit(First.Number, NzdOf(10m), Cash);
        var debit = AccountPosting.Debit(First.Number, NzdOf(10m), Cash);
        var (whole, noDebits, nothing) = (Balance(100m), Frozen(100m, 7, FreezeBlocks.Debits), Frozen(100m, 8, FreezeBlocks.AllActivity));

        Assert.That(transfer.ReasonToRefuse(Found((First, noDebits), (Second, whole))), Is.EqualTo(Because(First, 7, FreezeBlocks.Debits)));
        Assert.That(transfer.ReasonToRefuse(Found((First, whole), (Second, noDebits))), Is.Null, "money comes into an account that is frozen for debits");
        Assert.That(transfer.ReasonToRefuse(Found((First, nothing), (Second, whole))), Is.EqualTo(Because(First, 8, FreezeBlocks.AllActivity)));
        Assert.That(transfer.ReasonToRefuse(Found((First, whole), (Second, nothing))), Is.EqualTo(Because(Second, 8, FreezeBlocks.AllActivity)));
        Assert.That(transfer.ReasonToRefuse(Found((First, noDebits), (Second, nothing))), Is.EqualTo(Because(First, 7, FreezeBlocks.Debits)));
        Assert.That(credit.ReasonToRefuse(Found((First, noDebits))), Is.Null);
        Assert.That(credit.ReasonToRefuse(Found((First, nothing))), Is.EqualTo(Because(First, 8, FreezeBlocks.AllActivity)));
        Assert.That(debit.ReasonToRefuse(Found((First, noDebits))), Is.EqualTo(Because(First, 7, FreezeBlocks.Debits)));
        Assert.That(debit.ReasonToRefuse(Found((First, nothing))), Is.EqualTo(Because(First, 8, FreezeBlocks.AllActivity)));
    }

    [Test]
    public void A_frozen_account_is_a_reason_after_the_value_date_and_before_the_money()
    {
        var debit = AccountPosting.Debit(First.Number, NzdOf(10m), Cash);
        var spent = Found((First, Frozen(0m, 7, FreezeBlocks.Debits)));

        Assert.That(debit.ReasonToRefuse(spent), Is.EqualTo(Because(First, 7, FreezeBlocks.Debits)));
        Assert.That(
            (debit with { ValueDate = First.OpenedOn.AddDays(-1) }).ReasonToRefuse(spent),
            Is.EqualTo(new AccountPostingRefusal.ValueDateBeforeOpening(First.Number, First.OpenedOn)));
        Assert.That(AccountPosting.Debit(First.Number, Money.Of(10m, Usd), Cash).ReasonToRefuse(spent), Is.EqualTo(new AccountPostingRefusal.WrongCurrency(First.Number, Nzd)));
    }

    [Test]
    public void A_closed_account_is_a_reason_after_the_value_date_and_before_a_freeze()
    {
        var transfer = AccountPosting.Transfer(First.Number, Second.Number, NzdOf(10m));
        var closed = Balance(0m).InState(AccountState.Closed, First.OpenedOn);

        Assert.That(
            (transfer with { ValueDate = BusinessDate.Of(2027, 3, 1) }).ReasonToRefuse(Found((First, closed), (Second, closed))),
            Is.EqualTo(new AccountPostingRefusal.ValueDateBeforeOpening(First.Number, First.OpenedOn)));
        Assert.That(transfer.ReasonToRefuse(Found((First, closed), (Second, closed))), Is.EqualTo(new AccountPostingRefusal.AccountClosed(First.Number)));
        Assert.That(transfer.ReasonToRefuse(Found((First, Balance(100m)), (Second, closed))), Is.EqualTo(new AccountPostingRefusal.AccountClosed(Second.Number)));
        Assert.That(
            transfer.ReasonToRefuse(Found((First, Frozen(100m, 7, FreezeBlocks.Debits)), (Second, closed))), Is.EqualTo(new AccountPostingRefusal.AccountClosed(Second.Number)));
        Assert.That(
            transfer.ReasonToRefuse(Found((First, Balance(100m).InState(AccountState.Dormant, First.OpenedOn)), (Second, closed))),
            Is.EqualTo(new AccountPostingRefusal.AccountClosed(Second.Number)));
        Assert.That(
            transfer.ReasonToRefuse(Found((First, Frozen(0m, 7, FreezeBlocks.Debits).InState(AccountState.Closed, First.OpenedOn)), (Second, Balance(0m)))),
            Is.EqualTo(new AccountPostingRefusal.AccountClosed(First.Number)));
        Assert.That(AccountPosting.Credit(First.Number, NzdOf(1m), Cash).ReasonToRefuse(Found((First, closed))), Is.EqualTo(new AccountPostingRefusal.AccountClosed(First.Number)));
    }

    [Test]
    public void A_dormant_account_is_a_reason_when_money_leaves_it_after_a_freeze_and_before_the_money()
    {
        var transfer = AccountPosting.Transfer(First.Number, Second.Number, NzdOf(200m));
        var dormant = Balance(100m).InState(AccountState.Dormant, First.OpenedOn);

        Assert.That(transfer.ReasonToRefuse(Found((First, dormant), (Second, Balance(0m)))), Is.EqualTo(new AccountPostingRefusal.AccountDormant(First.Number)));
        Assert.That(transfer.ReasonToRefuse(Found((First, Balance(200m)), (Second, dormant))), Is.Null, "money comes into a dormant account");
        Assert.That(
            transfer.ReasonToRefuse(Found((First, Frozen(100m, 7, FreezeBlocks.Debits).InState(AccountState.Dormant, First.OpenedOn)), (Second, Balance(0m)))),
            Is.EqualTo(Because(First, 7, FreezeBlocks.Debits)));
        Assert.That(AccountPosting.Debit(First.Number, NzdOf(1m), Cash).ReasonToRefuse(Found((First, dormant))), Is.EqualTo(new AccountPostingRefusal.AccountDormant(First.Number)));
        Assert.That(AccountPosting.Credit(First.Number, NzdOf(1m), Cash).ReasonToRefuse(Found((First, dormant))), Is.Null);
    }

    [Test]
    public void A_value_date_before_the_opening_is_the_reason_before_a_dormant_account_and_before_the_money()
    {
        var debit = AccountPosting.Debit(First.Number, NzdOf(500m), Cash) with { ValueDate = First.OpenedOn.AddDays(-1) };
        var before = new AccountPostingRefusal.ValueDateBeforeOpening(First.Number, First.OpenedOn);

        Assert.That(debit.ReasonToRefuse(Found((First, Balance(100m).InState(AccountState.Dormant, First.OpenedOn)))), Is.EqualTo(before));
        Assert.That(debit.ReasonToRefuse(Found((First, Balance(0m).InState(AccountState.Closed, First.OpenedOn)))), Is.EqualTo(before));
        Assert.That(debit.ReasonToRefuse(Found((First, Frozen(100m, 7, FreezeBlocks.AllActivity)))), Is.EqualTo(before));
        Assert.That(
            (debit with { ValueDate = First.OpenedOn }).ReasonToRefuse(Found((First, Balance(100m).InState(AccountState.Dormant, First.OpenedOn)))),
            Is.EqualTo(new AccountPostingRefusal.AccountDormant(First.Number)),
            "on the opening date the state is the reason");
    }

    [Test]
    public void The_first_closed_account_that_a_posting_names_is_the_reason_to_refuse_its_reversal_and_nothing_else_is()
    {
        var closed = Balance(0m).InState(AccountState.Closed, First.OpenedOn);

        Assert.That(Reason(Balance(0m), Balance(100m)), Is.Null);
        Assert.That(Reason(Balance(0m), closed), Is.EqualTo(new AccountPostingRefusal.AccountClosed(Second.Number)));
        Assert.That(Reason(closed, closed), Is.EqualTo(new AccountPostingRefusal.AccountClosed(First.Number)));
        Assert.That(Reason(Frozen(0m, 7, FreezeBlocks.AllActivity), Balance(0m).InState(AccountState.Dormant, First.OpenedOn)), Is.Null);
        Assert.That(AccountPosting.ReasonToRefuseAReversal(PostingKind.Movement, []), Is.Null, "a GL posting names no account");

        static AccountPostingRefusal? Reason(AccountBalance first, AccountBalance second) =>
            AccountPosting.ReasonToRefuseAReversal(PostingKind.Movement, [new FoundAccount(First, first), new FoundAccount(Second, second)]);
    }

    /// <summary>PE2 R12 and PE4 R6.</summary>
    [TestCase(PostingKind.Accrual)]
    [TestCase(PostingKind.Interest)]
    [TestCase(PostingKind.Tax)]
    public void A_posting_of_another_kind_than_a_movement_is_not_reversed_whatever_its_accounts_are(PostingKind kind)
    {
        var reason = new AccountPostingRefusal.NotAMovement(kind);

        Assert.That(AccountPosting.ReasonToRefuseAReversal(kind, []), Is.EqualTo(reason));
        Assert.That(AccountPosting.ReasonToRefuseAReversal(kind, [new FoundAccount(First, Balance(100m))]), Is.EqualTo(reason));
        Assert.That(AccountPosting.ReasonToRefuseAReversal(kind, [new FoundAccount(First, Balance(0m).InState(AccountState.Closed, First.OpenedOn))]), Is.EqualTo(reason), "before accountClosed");
    }

    [TestCase("70.01", false)]
    [TestCase("70.00", true)]
    public void A_transfer_is_checked_against_what_is_not_on_hold(string amount, bool isTaken)
    {
        Assert.That(Money.TryRead(amount, Nzd, out var money), Is.True);

        var reason = AccountPosting.Transfer(First.Number, Second.Number, money!).ReasonToRefuse(Found((First, Balance(100m).WithHold(NzdOf(30m))), (Second, Balance(0m))));

        Assert.That(reason, isTaken ? Is.Null : Is.EqualTo(new AccountPostingRefusal.InsufficientFunds(NzdOf(70m))));
    }

    private static AccountBalance Frozen(decimal kept, long freeze, FreezeBlocks blocks) => Balance(kept).WithFreeze(new AccountFreezeInPlace(AccountFreezeId.Of(freeze), blocks));

    private static AccountPostingRefusal Because(PostingAccount account, long freeze, FreezeBlocks blocks) =>
        new AccountPostingRefusal.AccountFrozen(account.Number, AccountFreezeId.Of(freeze), blocks);

    [Test]
    public void A_credit_that_counts_from_the_opening_date_or_from_the_business_date_is_not_refused()
    {
        var credit = AccountPosting.Credit(First.Number, NzdOf(1m), Cash);
        var found = Found((First, Balance(0m)));

        Assert.That((credit with { ValueDate = First.OpenedOn }).ReasonToRefuse(found), Is.Null);
        Assert.That(credit.ReasonToRefuse(found), Is.Null);
        Assert.That(
            (credit with { ValueDate = First.OpenedOn.AddDays(-1) }).ReasonToRefuse(found),
            Is.EqualTo(new AccountPostingRefusal.ValueDateBeforeOpening(First.Number, First.OpenedOn)));
    }

    [TestCase("150.00", "30.00", "120.00")]
    [TestCase("0.00", "80.00", "-80.00")]
    [TestCase("0.00", "0.00", "0.00")]
    public void The_balance_on_a_value_date_is_the_credits_less_the_debits(string credits, string debits, string balance)
    {
        Assert.That(AccountBalance.OnAValueDate(AccountSums.Of(debits: Read(debits), credits: Read(credits))), Is.EqualTo(Read(balance)));

        static Money Read(string text) => Money.TryRead(text, Nzd, out var money) ? money : throw new ArgumentException(text);
    }

    private static IEnumerable<TestCaseData> Words()
    {
        yield return new TestCaseData(new AccountPostingRefusal.UnknownAccount(First.Number), "unknownAccount");
        yield return new TestCaseData(new AccountPostingRefusal.SameAccount(), "sameAccount");
        yield return new TestCaseData(new AccountPostingRefusal.WrongCurrency(First.Number, Nzd), "wrongCurrency");
        yield return new TestCaseData(new AccountPostingRefusal.ValueDateBeforeOpening(First.Number, First.OpenedOn), "valueDateBeforeOpening");
        yield return new TestCaseData(new AccountPostingRefusal.AccountClosed(First.Number), "accountClosed");
        yield return new TestCaseData(new AccountPostingRefusal.NotAMovement(PostingKind.Interest), "notAMovement");
        yield return new TestCaseData(new AccountPostingRefusal.AccountDormant(First.Number), "accountDormant");
        yield return new TestCaseData(new AccountPostingRefusal.AccountFrozen(First.Number, AccountFreezeId.Of(1), FreezeBlocks.Debits), "accountFrozen");
        yield return new TestCaseData(new AccountPostingRefusal.InsufficientFunds(NzdOf(1m)), "insufficientFunds");
    }

    [TestCaseSource(nameof(Words))]
    public void A_reason_is_written_as_its_word(AccountPostingRefusal reason, string word) => Assert.That(reason.Word, Is.EqualTo(word));
}
