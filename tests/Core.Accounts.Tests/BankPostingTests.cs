using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE2 R11: the bank's own postings to accounts, in the transaction of their caller.</summary>
public sealed class BankPostingTests : RestraintFixture
{
    public BankPostingTests() => PostsInterestAlone = true;

    private static readonly AskedBy Eod = AskedBy.Of("eod");

    /// <summary>An account id that no account has, on the shared test database either.</summary>
    private const long Nobodys = 9_000_000_000_000_000;

    private GlAccountNumber? _payable;

    private GlAccountNumber Payable => _payable ?? throw new InvalidOperationException("The test opened no interest payable.");

    [Test]
    public async Task A_credit_is_posted_with_its_kind_and_moves_the_balance_of_its_account()
    {
        await Start();
        var deposits = await Deposits();
        var account = await AccountWith(NzdOf(100m), deposits);
        var its = Interest(await IdOf(account), 5.29m);

        var answer = await Only(its);

        Assert.That(answer, Is.InstanceOf<BankPostingAnswer.Posted>());
        var posted = (BankPostingAnswer.Posted)answer;
        Assert.That(posted.BookingDate, Is.EqualTo(First));
        var posting = (await Postings.Read(posted.PostingId, CancellationToken.None))!;
        Assert.That((posting.Kind, posting.BookingDate, posting.ValueDate, posting.AskedBy, posting.Narrative), Is.EqualTo((PostingKind.Interest, First, First, "eod", (Narrative?)null)));
        Assert.That(posting.Lines, Is.EqualTo(new[]
        {
            PostingLine.Of(Payable, Side.Debit, NzdOf(5.29m)),
            PostingLine.Of(deposits, Side.Credit, NzdOf(5.29m), await IdOf(account), LineNumber.Of(2)),
        }));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(105.29m), 2)));
    }

    [Test]
    public async Task Nothing_of_it_stays_when_the_caller_rolls_its_transaction_back()
    {
        await Start();
        var account = await AccountWith(NzdOf(100m));
        var its = Interest(await IdOf(account), 5.29m);

        await RolledBack(its);

        Assert.That(await Postings.Read(its.Reference, CancellationToken.None), Is.Null);
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(100m), 1)));
    }

    [Test]
    public async Task It_is_booked_on_the_date_whose_close_it_is_for_and_only_while_that_date_is_closing()
    {
        await Start();
        var account = await AccountWith(NzdOf(100m));
        var id = await IdOf(account);

        Assert.That(await Post(First, Interest(id, 1m)), Is.EqualTo(new BankPostingsOutcome.NotClosing(NotClosingReason.Open)));
        await StartAlone();
        Assert.That(await Post(null, Interest(id, 1m)), Is.InstanceOf<BankPostingsOutcome.NotTakingBusiness>());
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(100m), 1)), "neither wrote a row");

        var answer = Answers(await Post(First, Interest(id, 1m))).Single();

        Assert.That((answer as BankPostingAnswer.Posted)?.BookingDate, Is.EqualTo(First));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(101m), 2)));
    }

    [Test]
    public async Task A_dormant_account_a_frozen_one_and_one_whose_money_is_on_hold_take_a_credit_and_a_debit()
    {
        await Start();
        var (dormant, frozen, onHold) = (await AccountWith(NzdOf(10m)), await AccountWith(NzdOf(10m)), await AccountWithHold(10m, 10m));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(dormant, AccountState.Dormant));
        await Placed(PlaceFreeze(frozen, FreezeBlocks.AllActivity));

        foreach (var account in new[] { dormant, frozen, onHold })
        {
            var id = await IdOf(account);

            Assert.That(await Only(Interest(id, 1m)), Is.InstanceOf<BankPostingAnswer.Posted>());
            Assert.That(await Only(Interest(id, 12m, Side.Debit)), Is.InstanceOf<BankPostingAnswer.Posted>(), "a debit is not checked against what is available");

            Assert.That((await ReadAccount(account))!.Balance.Kept, Is.EqualTo(NzdOf(-1m)));
        }
    }

    [Test]
    public async Task What_the_bank_cannot_post_is_refused_and_what_comes_after_it_is_still_posted()
    {
        await Start(Usd);
        var payableInUsd = await Database.OpenGlAccount(GlAccountType.Liability, Usd, clock: Clock);
        var (closed, _) = await ClosedAccount(await Cash());
        var (account, last) = (await AccountWith(NzdOf(10m)), await AccountWith(NzdOf(10m)));
        var (closedId, id, lastId) = (await IdOf(closed), await IdOf(account), await IdOf(last));
        var nobody = AccountId.Of(Nobodys);
        BankPosting[] asked =
        [
            Interest(closedId, 1m),
            BankPosting.Of(NewReference(), PostingKind.Interest, id, Side.Credit, Money.Of(1m, Usd), payableInUsd),
            BankPosting.Of(NewReference(), PostingKind.Interest, id, Side.Credit, NzdOf(1m), GlAccountNumber.Of("NO-SUCH")),
            Interest(lastId, 1m),
            Interest(nobody, 1m),
        ];

        var answers = Answers(await Post(null, asked));

        Assert.That(answers.Where((_, at) => at != 3), Is.EqualTo(new BankPostingAnswer[]
        {
            new BankPostingAnswer.Refused(new BankPostingRefusal.AccountClosed()),
            new BankPostingAnswer.Refused(new BankPostingRefusal.WrongCurrency(Nzd)),
            new BankPostingAnswer.RefusedByTheLedger(new RefusalReason.UnknownGlAccount(1, GlAccountNumber.Of("NO-SUCH"))),
            new BankPostingAnswer.Refused(new BankPostingRefusal.UnknownAccount()),
        }));
        Assert.That(answers[3], Is.InstanceOf<BankPostingAnswer.Posted>());
        foreach (var refused in asked.Where((_, at) => at != 3))
        {
            Assert.That(await Postings.Read(refused.Reference, CancellationToken.None), Is.Null);
        }

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(10m), 1)));
        Assert.That(await BalanceRow(last), Is.EqualTo(Holds(NzdOf(11m), 2)));
    }

    [Test]
    public async Task A_repeat_is_answered_from_its_posting_and_moves_nothing()
    {
        await Start();
        var account = await AccountWith(NzdOf(100m));
        var id = await IdOf(account);
        var its = Interest(id, 5.29m);
        var posted = (BankPostingAnswer.Posted)await Only(its);

        Assert.That(await Only(its), Is.EqualTo(new BankPostingAnswer.AlreadyPosted(posted.PostingId, First)));

        BankPostingAnswer used = new BankPostingAnswer.RefusedByTheLedger(new RefusalReason.ReferenceUsed(posted.PostingId));
        Assert.That(await Only(BankPosting.Of(its.Reference, its.Kind, id, Side.Credit, NzdOf(5.30m), Payable)), Is.EqualTo(used), "another amount");
        Assert.That(await Only(BankPosting.Of(its.Reference, PostingKind.Accrual, id, Side.Credit, NzdOf(5.29m), Payable)), Is.EqualTo(used), "another kind");
        Assert.That(await Only(BankPosting.Of(its.Reference, its.Kind, AccountId.Of(Nobodys), Side.Credit, NzdOf(5.29m), Payable)), Is.EqualTo(used), "an account that nobody has");
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(105.29m), 2)));

        // The answer comes from the posting, also once the account takes nothing any more.
        await Posted(Debit(account, NzdOf(105.29m), await Cash()));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(account, AccountState.Closed));
        Assert.That(await Only(its), Is.EqualTo(new BankPostingAnswer.AlreadyPosted(posted.PostingId, First)));
    }

    [Test]
    public async Task Many_are_posted_at_once_and_the_lines_of_one_account_follow_each_other()
    {
        await Start();
        var accounts = new List<AccountNumber> { await AccountWith(NzdOf(1m)), await AccountWith(NzdOf(2m)), await AccountWith(NzdOf(3m)) };
        var ids = new List<AccountId>();
        foreach (var account in accounts)
        {
            ids.Add(await IdOf(account));
        }

        var answers = Answers(await Post(null, Interest(ids[0], 1m), Interest(ids[1], 5m), Interest(ids[1], 2m, Side.Debit), Interest(ids[2], 1m)));

        Assert.That(answers, Has.Count.EqualTo(4).And.All.InstanceOf<BankPostingAnswer.Posted>());
        Assert.That(await BalanceRow(accounts[0]), Is.EqualTo(Holds(NzdOf(2m), 2)));
        Assert.That(await BalanceRow(accounts[1]), Is.EqualTo(Holds(NzdOf(5m), 3)));
        Assert.That(await BalanceRow(accounts[2]), Is.EqualTo(Holds(NzdOf(4m), 2)));
        var withdrawn = (await Postings.Read(((BankPostingAnswer.Posted)answers[2]).PostingId, CancellationToken.None))!;
        Assert.That(withdrawn.Lines.Select(line => (line.Side, line.Account, line.LineNumber?.Value)), Is.EqualTo(new[] { (Side.Debit, (AccountId?)ids[1], (long?)3), (Side.Credit, null, null) }));
    }

    [Test]
    public async Task A_list_that_is_none_is_a_mistake_of_the_caller()
    {
        await Start();
        var (one, other) = (await IdOf(await NewAccount()), await IdOf(await NewAccount()));

        Assert.That(() => Post(null, Interest(other, 1m), Interest(one, 1m)), Throws.ArgumentException);
        Assert.That(() => Post(null), Throws.ArgumentException);
        Assert.That(() => Post(null, [.. Enumerable.Range(0, 1_001).Select(_ => Interest(one, 1m))]), Throws.ArgumentException);
        Assert.That(() => BankPosting.Of(NewReference(), PostingKind.Movement, one, Side.Credit, NzdOf(1m), Payable), Throws.ArgumentException);
        Assert.That(() => BankPosting.Of(NewReference(), PostingKind.Interest, one, Side.Credit, NzdOf(0m), Payable), Throws.ArgumentException);
        Assert.That(() => BankPosting.Of(NewReference(), PostingKind.Interest, one, Side.Credit, NzdOf(-1m), Payable), Throws.ArgumentException);
    }

    [Test]
    public async Task It_holds_the_lock_on_its_account_and_on_no_other_until_the_caller_ends()
    {
        await Start();
        var (cash, account, other) = (await Cash(), await AccountWith(NzdOf(10m)), await AccountWith(NzdOf(10m)));
        var its = Interest(await IdOf(account), 1m);
        var (made, end) = (new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

        var open = Transactions(Patient).RecordOnce(
            async (transaction, token) =>
            {
                var outcome = await BankPostings.Post(transaction, [its], null, Eod, token);
                made.SetResult();
                await end.Task;
                return outcome;
            },
            CancellationToken.None);
        await Task.WhenAny(made.Task, open);
        Assert.That(made.Task.IsCompletedSuccessfully, Is.True, "the test holds a bank posting open");
        Assert.That(await Debit(account, NzdOf(1m), cash, lockTimeout: Brief), Is.EqualTo(new AccountPostingOutcome.TryAgainLater()));
        await Posted(Debit(other, NzdOf(1m), cash, lockTimeout: Brief));

        end.SetResult();
        await open;
        await Posted(Debit(account, NzdOf(11m), cash));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(0m), 3)));
    }

    private BankPostings BankPostings => new(Taking, new PostingEngine(Taking, Clock), Postings);

    /// <summary>Makes a database of the test's own: postings of interest that no interest payment stands beside are not for one that tests share.</summary>
    private async Task Start(params Currency[] others)
    {
        await InFastForward(others);
        _payable = await Database.OpenGlAccount(GlAccountType.Liability, Nzd, clock: Clock);
    }

    private BankPosting Interest(AccountId account, decimal amount, Side side = Side.Credit) => BankPosting.Of(NewReference(), PostingKind.Interest, account, side, NzdOf(amount), Payable);

    /// <summary>Makes the bank postings in a transaction of the test, which commits.</summary>
    private async Task<BankPostingsOutcome> Post(BusinessDate? closing, params BankPosting[] asked)
    {
        var run = await Transactions().RecordOnce((transaction, token) => BankPostings.Post(transaction, asked, closing, Eod, token), CancellationToken.None);
        return ((UseCaseOutcome<BankPostingsOutcome>.Done)run).Value;
    }

    private async Task<BankPostingAnswer> Only(BankPosting asked) => Answers(await Post(null, asked)).Single();

    private static IReadOnlyList<BankPostingAnswer> Answers(BankPostingsOutcome outcome)
    {
        Assert.That(outcome, Is.InstanceOf<BankPostingsOutcome.Answered>());
        return ((BankPostingsOutcome.Answered)outcome).Answers;
    }

    /// <summary>Makes a bank posting, and ends its transaction by a fault of the test's own.</summary>
    private async Task RolledBack(BankPosting asked)
    {
        var posted = false;
        try
        {
            await Transactions().RecordOnce<BankPostingsOutcome>(
                async (transaction, token) =>
                {
                    posted = Answers(await BankPostings.Post(transaction, [asked], null, Eod, token)).Single() is BankPostingAnswer.Posted;
                    throw new TestFault();
                },
                CancellationToken.None);
        }
        catch (TestFault)
        {
        }

        Assert.That(posted, Is.True, "the bank posting was made before the transaction was rolled back");
    }

    private sealed class TestFault : Exception;
}
