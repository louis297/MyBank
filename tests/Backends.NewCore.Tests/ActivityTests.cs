using MyBank.Backends.NewCore.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing;
using AccountNumber = MyBank.Core.Accounts.Domain.AccountNumber;
using PortAccountNumber = MyBank.Backends.Port.Domain.AccountNumber;

namespace MyBank.Backends.NewCore.Tests;

/// <summary>MG1 R8 and R15 to R19: the account, the intake position, a page with its balance, and the answers of a read of activity.</summary>
public sealed class ActivityTests : AdapterFixture
{
    [Test]
    public async Task A_text_that_is_no_account_number_of_the_bank_is_an_unknown_account_and_the_core_is_not_asked()
    {
        await OnTheSharedDatabase();

        var answer = await WithNoStore.ActivityAfter(PortAccountNumber.Of("99-0009-0000001-000"), null, CancellationToken.None);

        Assert.That(answer, Is.EqualTo(new ActivityAnswer.UnknownAccount()));
    }

    [Test]
    public async Task An_account_number_that_no_account_has_is_an_unknown_account()
    {
        await OnTheSharedDatabase();

        Assert.That(await Backend.ActivityAfter(OnThePort(Nobodys()), null, CancellationToken.None), Is.EqualTo(new ActivityAnswer.UnknownAccount()));
    }

    [Test]
    public async Task A_closed_account_gives_its_lines_and_a_balance_of_zero()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        await Posted(Credit(account, NzdOf(10m), cash));
        await Posted(Debit(account, NzdOf(10m), cash));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(account, AccountState.Closed));

        var page = await PageOf(account);

        Assert.That(page.Items.Select(Signed), Is.EqualTo(new[] { 10m, -10m }));
        Assert.That((page.IsLast, page.Balance), Is.EqualTo((true, NzdOf(0m))));
    }

    [Test]
    public async Task An_account_with_no_line_has_a_last_page_with_no_item_and_no_position()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount(currency: Usd);

        var page = await PageOf(account);

        Assert.That(page.Items, Is.Empty);
        Assert.That((page.Position, page.IsLast, page.Balance), Is.EqualTo(((IntakePosition?)null, true, Money.Zero(Usd))));
    }

    [Test]
    public async Task The_position_is_the_line_number_of_the_last_line_and_after_it_there_is_nothing_but_the_balance()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        foreach (var amount in new[] { 1m, 2m, 3m })
        {
            await Posted(Credit(account, NzdOf(amount), cash));
        }

        var first = await PageOf(account);
        var second = await PageOf(account, first.Position!.Text);

        Assert.That((first.Position.Text, first.IsLast, first.Balance, first.Items.Count), Is.EqualTo(("1:3", true, NzdOf(6m), 3)));
        Assert.That((second.Position!.Text, second.IsLast, second.Balance, second.Items.Count), Is.EqualTo(("1:3", true, NzdOf(6m), 0)));
        Assert.That((await PageOf(account, "1:1")).Items, Is.EqualTo(first.Items.Skip(1)), "a position can be made for any line");
    }

    [Test]
    public async Task Many_lines_come_100_at_a_time_each_once_and_in_order_and_the_last_page_alone_has_the_balance()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        await CreditEach(account, cash, Enumerable.Range(1, 250));

        var first = await PageOf(account);
        var second = await PageOf(account, first.Position!.Text);
        var third = await PageOf(account, second.Position!.Text);

        Assert.That(
            new[] { first, second, third }.Select(page => (page.Items.Count, page.Position!.Text, page.IsLast, page.Balance)),
            Is.EqualTo(new[] { (100, "1:100", false, null), (100, "1:200", false, null), (50, "1:250", true, NzdOf(31_375m)) }));
        Assert.That(first.Items.Concat(second.Items).Concat(third.Items).Select(Signed), Is.EqualTo(Enumerable.Range(1, 250)));
    }

    [Test]
    public async Task A_page_of_100_lines_that_are_all_is_the_last()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        await CreditEach(account, cash, Enumerable.Repeat(1, 100));

        var page = await PageOf(account);

        Assert.That((page.Items.Count, page.IsLast, page.Balance), Is.EqualTo((100, true, NzdOf(100m))));
    }

    [Test]
    public async Task A_line_that_is_posted_between_two_calls_is_on_the_next_page_and_no_item_changes()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        var credit = await Posted(Credit(account, NzdOf(50m), cash));
        await Posted(Debit(account, NzdOf(20m), cash));
        var before = await PageOf(account);

        await Posted(Reverse(credit.Id));

        Assert.That((await PageOf(account)).Items.Take(2), Is.EqualTo(before.Items));
        var next = await PageOf(account, before.Position!.Text);
        Assert.That((next.Items.Count, next.Position!.Text, next.Balance), Is.EqualTo((1, "1:3", NzdOf(-20m))));
    }

    /// <summary>Credits an account with each amount, one after the other.</summary>
    private async Task CreditEach(AccountNumber account, GlAccountNumber from, IEnumerable<int> amounts)
    {
        foreach (var amount in amounts)
        {
            Assert.That(await Credit(account, NzdOf(amount), from), Is.InstanceOf<AccountPostingOutcome.Posted>());
        }
    }

    [TestCase("1:65:2994")]
    [TestCase("2:5")]
    [TestCase("57")]
    [TestCase("1:")]
    [TestCase("1:0")]
    [TestCase("1:-1")]
    [TestCase("1: 5")]
    [TestCase("1:9223372036854775808")]
    public async Task A_text_that_is_no_position_of_this_adapter_is_a_fault_and_no_answer(string text)
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();

        Assert.That(
            async () => await Backend.ActivityAfter(OnThePort(account), IntakePosition.Of(text), CancellationToken.None),
            Throws.ArgumentException.With.Message.Contains(text));
    }

    [Test]
    public async Task A_position_above_the_last_line_of_the_account_is_unreachable_with_both_numbers_and_a_person_is_told()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        await Posted(Credit(account, NzdOf(1m), await Cash()));

        var answer = await Backend.ActivityAfter(OnThePort(account), IntakePosition.Of("1:57"), CancellationToken.None);

        Assert.That(answer, Is.InstanceOf<ActivityAnswer.Unreachable>());
        Assert.That(((ActivityAnswer.Unreachable)answer).Reason, Does.Contain("57").And.Contains("is 1"));
        Assert.That(ErrorLines, Has.Count.EqualTo(1));
        Assert.That(ErrorLines.Single(), Does.Contain("57").And.Contains("is 1").And.Contains(account.Value));
    }

    [Test]
    public async Task A_hold_takes_nothing_off_the_balance()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(100m));
        await Placed(PlaceHold(account, NzdOf(40m)));

        Assert.That((await PageOf(account)).Balance, Is.EqualTo(NzdOf(100m)));
    }

    [Test]
    public async Task While_a_date_is_closing_the_activity_is_read_and_the_balance_is_the_sum_of_its_lines()
    {
        await InFastForward();
        var account = await AccountWith(NzdOf(100m));
        await Posted(Debit(account, NzdOf(30m), await Cash()));
        await StartAlone();

        var page = await PageOf(account);

        Assert.That((page.IsLast, page.Items.Sum(Signed), page.Balance), Is.EqualTo((true, 70m, NzdOf(70m))));
    }

    /// <summary>
    /// A step of EOD writes an interest payment and its tax in one transaction (PE3 R23). A read that comes between the two writes and their commit waits for nothing, and
    /// gives neither of them; one that comes afterwards gives both.
    /// </summary>
    [Test]
    public async Task What_a_step_writes_on_a_date_that_is_closing_is_read_whole_or_not_at_all()
    {
        await InFastForward();
        PostsInterestAlone = true;
        var account = await AccountWith(NzdOf(100m));
        var (id, payable) = (await IdOf(account), await Database.OpenGlAccount(GlAccountType.Liability, Nzd, clock: Clock));
        await StartAlone();
        BankPosting[] written =
        [
            BankPosting.Of(NewReference(), PostingKind.Interest, id, Side.Credit, NzdOf(5m), payable),
            BankPosting.Of(NewReference(), PostingKind.Tax, id, Side.Debit, NzdOf(1m), payable),
        ];
        ActivityPage? meanwhile = null;

        var step = await Transactions().RecordOnce(
            async (transaction, token) =>
            {
                var outcome = await new BankPostings(Taking, new PostingEngine(Taking, Clock), Postings).Post(transaction, written, First, AskedBy.Of("eod"), token);
                meanwhile = await PageOf(account);
                return outcome;
            },
            CancellationToken.None);

        var answers = ((step as UseCaseOutcome<BankPostingsOutcome>.Done)?.Value as BankPostingsOutcome.Answered)?.Answers;
        Assert.That(answers, Has.Count.EqualTo(2).And.All.InstanceOf<BankPostingAnswer.Posted>());
        Assert.That((meanwhile!.IsLast, meanwhile.Items.Count, meanwhile.Balance), Is.EqualTo((true, 1, NzdOf(100m))), "before the commit");
        var page = await PageOf(account);
        Assert.That((page.IsLast, page.Items.Count, page.Items.Sum(Signed), page.Balance), Is.EqualTo((true, 3, 104m, NzdOf(104m))), "after it");
    }

    [Test]
    public async Task A_store_that_failed_is_unreachable_with_the_type_of_the_exception_and_none_of_its_text()
    {
        await OnTheSharedDatabase();

        var answer = await WithNoStore.ActivityAfter(OnThePort(Nobodys()), null, CancellationToken.None);

        Assert.That(answer, Is.EqualTo(new ActivityAnswer.Unreachable("The store of the new core failed: SqlException")));
        Assert.That(ErrorLines, Is.Empty, "whoever called the port logs it");
    }

    [Test]
    public async Task A_call_that_its_caller_has_cancelled_is_cancelled_and_no_failed_store()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        Assert.That(async () => await Backend.ActivityAfter(OnThePort(account), null, cancelled.Token), Throws.InstanceOf<OperationCanceledException>());
    }
}
