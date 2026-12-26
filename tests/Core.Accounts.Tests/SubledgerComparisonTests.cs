using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL6 R7 and R8, and PE5 R8: the comparison of the subledger with the GL. Its two figures are added up from the tables of two projects.</summary>
public sealed class SubledgerComparisonTests : ProofFixture
{
    private static readonly GlAccountNumber Savings1 = GlAccountNumber.Of("2020-NZD");

    /// <summary>An account that differs by these, with its kept balance and the balance of its lines, and its amount on hold and its holds in place.</summary>
    private async Task<string> Differs(AccountNumber account, string words, decimal kept, decimal lines, decimal onHold = 0m, decimal holds = 0m) =>
        Text(await IdOf(account), account, Deposits1, words, $"{NzdOf(kept)}/{NzdOf(lines)} {NzdOf(onHold)}/{NzdOf(holds)}");

    private static string Text(AccountId id, AccountNumber? number, GlAccountNumber glAccount, string words, string figures) => $"{id} {number?.Value ?? "none"} {glAccount} {words} {figures}";

    /// <summary>Each account that differs as one line of text.</summary>
    private static IReadOnlyList<string> AccountText(SubledgerComparison comparison)
    {
        Assert.That(comparison.DifferingAccounts, Is.EqualTo(comparison.Accounts.Count));
        return
        [
            .. comparison.Accounts.Select(its => Text(
                its.Id, its.Number, its.GlAccount, string.Join('+', its.Differences.Select(difference => difference.Word())), its.Figures is { } figures ? $"{figures.KeptBalance}/{figures.LinesBalance} {figures.AmountOnHold}/{figures.HoldsInPlace}" : "-")),
        ];
    }

    private static PostingLine CreditOf(GlAccountNumber under, decimal amount, AccountId account, long lineNumber) =>
        PostingLine.Of(under, Side.Credit, NzdOf(amount), account, LineNumber.Of(lineNumber));

    [Test]
    public async Task A_GL_account_that_no_account_stands_under_agrees_with_zero()
    {
        await ACore();

        var comparison = await Compare();

        Assert.That(GlText(comparison), Is.EqualTo(new[] { "2010-NZD: 0 accounts, 0.00 - 0.00 = 0.00 NZD" }), "cash has no subledger");
        await TheBooksAgree();
    }

    [Test]
    public async Task The_kept_balances_of_the_accounts_are_the_balance_of_their_GL_account()
    {
        await ACore();
        var (first, second) = (await AccountWith(300m), await AccountWith(120m));
        await NewAccount(Deposits1);
        await Posted(Transfer(first, second, NzdOf(50m)));
        await Posted(Debit(second, NzdOf(20m), Cash1));

        var comparison = await Compare();

        Assert.That(GlText(comparison), Is.EqualTo(new[] { "2010-NZD: 3 accounts, 400.00 - 400.00 = 0.00 NZD" }));
        await TheBooksAgree();
    }

    [Test]
    public async Task Balances_below_zero_agree()
    {
        await ACore();
        var account = await NewAccount(Deposits1);
        var credit = await Posted(Credit(account, NzdOf(100m), Cash1));
        await Posted(Debit(account, NzdOf(100m), Cash1));
        await Posted(Reverse(credit.Id));

        Assert.That(GlText(await Compare()), Is.EqualTo(new[] { "2010-NZD: 1 accounts, -100.00 - -100.00 = 0.00 NZD" }));
        await TheBooksAgree();
    }

    [Test]
    public async Task Each_liability_is_compared_in_its_currency_by_the_order_of_the_GL_account_numbers()
    {
        await ACore(Usd);
        var (cash, deposits) = (GlAccountNumber.Of("1010-USD"), GlAccountNumber.Of("2010-USD"));
        await Open(cash, GlAccountType.Asset, Usd);
        await Open(deposits, GlAccountType.Liability, Usd, hasSubledger: true);
        await Open(Savings1, GlAccountType.Liability, hasSubledger: true);
        await AccountWith(70m);
        await AccountWith(Money.Of(5m, Usd), deposits, cash);
        await AccountWith(NzdOf(9m), Savings1, Cash1);

        Assert.That(GlText(await Compare()), Is.EqualTo(new[]
        {
            "2010-NZD: 1 accounts, 70.00 - 70.00 = 0.00 NZD", "2010-USD: 1 accounts, 5.00 - 5.00 = 0.00 USD", "2020-NZD: 1 accounts, 9.00 - 9.00 = 0.00 NZD",
        }));
        await TheBooksAgree();
    }

    [Test]
    public async Task Holds_freezes_and_changes_of_state_leave_it_agreeing()
    {
        await ACore();
        var held = await AccountWith(100m);
        await Placed(PlaceHold(held, NzdOf(10m)));
        await Released(ReleaseHold(await Placed(PlaceHold(held, NzdOf(20m)))));
        await Placed(PlaceHold(held, NzdOf(30m)));
        var frozen = await AccountWith(100m);
        await Lifted(LiftFreeze(await Placed(PlaceFreeze(frozen))));
        await Placed(PlaceFreeze(frozen));
        var opened = await AccountWith(100m);
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(opened, AccountState.Dormant));
        await Changed(AccountState.Dormant, AccountState.Open, ChangeState(opened, AccountState.Open));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(await NewAccount(Deposits1), AccountState.Closed));

        Assert.That(GlText(await Compare()), Is.EqualTo(new[] { "2010-NZD: 4 accounts, 300.00 - 300.00 = 0.00 NZD" }));
        await TheBooksAgree();
    }

    [Test]
    public async Task A_kept_balance_that_is_wrong_is_found()
    {
        await ACore();
        await AccountWith(5m);
        var account = await AccountWith(100m);
        await WriteBalance(account, "KeptBalance = 100.01");

        var comparison = await Compare();

        Assert.That(GlText(comparison), Is.EqualTo(new[] { "2010-NZD: 2 accounts, 105.01 - 105.00 = 0.01 NZD, differs" }));
        Assert.That(AccountText(comparison), Is.EqualTo(new[] { await Differs(account, "keptBalance", 100.01m, 100m) }));
        Assert.That(comparison.Agrees, Is.False);

        await WriteBalance(account, "KeptBalance = 100.00");
        await TheBooksAgree();
    }

    [Test]
    public async Task Lines_of_an_account_id_that_no_account_has_are_found()
    {
        await ACore();
        await AccountWith(100m);
        WroteWrongRows = true;
        var posting = await Database.WritePosting(First, PostingLine.Of(Cash1, Side.Debit, NzdOf(25m)), CreditOf(Deposits1, 25m, AccountId.Of(999), 1));

        var comparison = await Compare();

        Assert.That(GlText(comparison), Is.EqualTo(new[] { "2010-NZD: 1 accounts, 100.00 - 125.00 = -25.00 NZD, differs" }));
        Assert.That(AccountText(comparison), Is.EqualTo(new[] { "999 none 2010-NZD noAccount -" }));

        await Database.RemovePosting(posting);
        await TheBooksAgree();
    }

    [Test]
    public async Task An_account_with_no_balance_row_is_found()
    {
        await ACore();
        var account = await AccountWith(100m);
        var id = await IdOf(account);
        await Write($"DELETE FROM core.AccountBalance WHERE AccountId = {id}");

        var comparison = await Compare();

        Assert.That(GlText(comparison), Is.EqualTo(new[] { "2010-NZD: 1 accounts, 0.00 - 100.00 = -100.00 NZD, differs" }));
        Assert.That(AccountText(comparison), Is.EqualTo(new[] { $"{id} {account.Value} 2010-NZD noBalanceRow -" }));

        await Write($"INSERT INTO core.AccountBalance (AccountId, Currency, KeptBalance, LastLineNumber, AmountOnHold, AccountState, UnusedSince) VALUES ({id}, N'NZD', 100, 1, 0, N'open', '{First}')");
        await TheBooksAgree();
    }

    [Test]
    public async Task A_line_against_another_liability_than_the_accounts_own_is_found()
    {
        await ACore();
        await Open(Savings1, GlAccountType.Liability, hasSubledger: true);
        var account = await AccountWith(100m);
        WroteWrongRows = true;
        var posting = await Database.WritePosting(First, PostingLine.Of(Cash1, Side.Debit, NzdOf(10m)), CreditOf(Savings1, 10m, await IdOf(account), 2));
        await WriteBalance(account, "KeptBalance = 110, LastLineNumber = 2");

        var comparison = await Compare();

        Assert.That(GlText(comparison), Is.EqualTo(new[]
        {
            "2010-NZD: 1 accounts, 110.00 - 100.00 = 10.00 NZD, differs", "2020-NZD: 0 accounts, 0.00 - 10.00 = -10.00 NZD, differs",
        }));
        Assert.That(AccountText(comparison), Is.EqualTo(new[] { await Differs(account, "glAccount", 110m, 110m) }));

        await Database.RemovePosting(posting);
        await WriteBalance(account, "KeptBalance = 100, LastLineNumber = 1");
        await TheBooksAgree();
    }

    [Test]
    public async Task Line_numbers_that_are_not_those_of_the_lines_are_found()
    {
        await ACore();
        var (last, gap) = (await AccountWith(100m), await AccountWith(100m));
        await Posted(Credit(last, NzdOf(10m), Cash1));
        await WriteBalance(last, "LastLineNumber = 3");
        var posting = await Database.WritePosting(First, PostingLine.Of(Cash1, Side.Debit, NzdOf(10m)), CreditOf(Deposits1, 10m, await IdOf(gap), 3));
        await WriteBalance(gap, "KeptBalance = 110, LastLineNumber = 2");

        var comparison = await Compare();

        Assert.That(GlText(comparison), Is.EqualTo(new[] { "2010-NZD: 2 accounts, 220.00 - 220.00 = 0.00 NZD" }));
        Assert.That(AccountText(comparison), Is.EqualTo(new[] { await Differs(last, "lineNumbers", 110m, 110m), await Differs(gap, "lineNumbers", 110m, 110m) }));
        Assert.That(comparison.Agrees, Is.False, "an account differs, though every GL account agrees");

        await WriteBalance(last, "LastLineNumber = 2");
        await Database.RemovePosting(posting);
        await WriteBalance(gap, "KeptBalance = 100, LastLineNumber = 1");
        await TheBooksAgree();
    }

    /// <summary>Holds that these accounts differ, and that their GL account agrees all the same: none of this is of money that was posted.</summary>
    private async Task DifferWithAGlAccountThatAgrees(params string[] expected)
    {
        var comparison = await Compare();
        Assert.That(AccountText(comparison), Is.EqualTo(expected));
        Assert.That((comparison.GlAccounts.All(its => its.Agrees), comparison.Agrees), Is.EqualTo((true, false)));
    }

    [Test]
    public async Task An_amount_on_hold_that_is_not_the_holds_in_place_is_found()
    {
        await ACore();
        var (more, released) = (await AccountWith(100m), await AccountWith(100m));
        await Placed(PlaceHold(more, NzdOf(5m)));
        await Placed(PlaceHold(more, NzdOf(15m)));
        await WriteBalance(more, "AmountOnHold = 30");
        await Released(ReleaseHold(await Placed(PlaceHold(released, NzdOf(40m)))));
        await WriteBalance(released, "AmountOnHold = 40");

        await DifferWithAGlAccountThatAgrees(await Differs(more, "amountOnHold", 100m, 100m, 30m, 20m), await Differs(released, "amountOnHold", 100m, 100m, 40m, 0m));

        await WriteBalance(more, "AmountOnHold = 20");
        await WriteBalance(released, "AmountOnHold = 0");
        await TheBooksAgree();
    }

    [Test]
    public async Task A_state_that_the_last_change_did_not_go_to_is_found()
    {
        await ACore();
        var (never, dormant) = (await AccountWith(100m), await AccountWith(100m));
        await WriteBalance(never, "AccountState = N'dormant'");
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(dormant, AccountState.Dormant));
        await Changed(AccountState.Dormant, AccountState.Open, ChangeState(dormant, AccountState.Open));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(dormant, AccountState.Dormant));
        await WriteBalance(dormant, "AccountState = N'open'");

        await DifferWithAGlAccountThatAgrees(await Differs(never, "accountState", 100m, 100m), await Differs(dormant, "accountState", 100m, 100m));

        await WriteBalance(never, "AccountState = N'open'");
        await WriteBalance(dormant, "AccountState = N'dormant'");
        await TheBooksAgree();
    }

    [Test]
    public async Task An_account_freeze_that_is_not_the_one_in_place_is_found()
    {
        await ACore();
        var (notNamed, lifted, two) = (await AccountWith(100m), await AccountWith(100m), await AccountWith(100m));
        var (first, second, third) = (await Placed(PlaceFreeze(notNamed)), await Placed(PlaceFreeze(lifted)), await Placed(PlaceFreeze(two)));
        await WriteBalance(notNamed, "AccountFreezeId = NULL, FreezeBlocks = NULL");
        await Lifted(LiftFreeze(second));
        await WriteBalance(lifted, $"AccountFreezeId = {second}, FreezeBlocks = N'debits'");
        await Write(
            "INSERT INTO core.AccountFreeze (AccountId, Blocks, Reason, PlacedOn, PlacedBy, PlacedAt, RequestId) " +
            $"SELECT AccountId, Blocks, Reason, PlacedOn, PlacedBy, PlacedAt, N'{NewRequest()}' FROM core.AccountFreeze WHERE AccountFreezeId = {third}");

        await DifferWithAGlAccountThatAgrees(
            await Differs(notNamed, "accountFreeze", 100m, 100m), await Differs(lifted, "accountFreeze", 100m, 100m), await Differs(two, "accountFreeze", 100m, 100m));

        await WriteBalance(notNamed, $"AccountFreezeId = {first}, FreezeBlocks = N'debits'");
        await WriteBalance(lifted, "AccountFreezeId = NULL, FreezeBlocks = NULL");
        await Write($"DELETE FROM core.AccountFreeze WHERE AccountFreezeId > {third}");
        await TheBooksAgree();
    }

    /// <summary>PE5 R8.</summary>
    [Test]
    public async Task A_date_since_which_an_account_is_unused_that_the_records_do_not_say_is_found()
    {
        await ACore();
        var (never, used, opened) = (await NewAccount(Deposits1), await AccountWith(100m), await AccountWith(100m));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(opened, AccountState.Dormant));
        await OnDay(2);
        await Posted(Debit(used, NzdOf(10m), Cash1));
        await OnDay(3);
        await Changed(AccountState.Dormant, AccountState.Open, ChangeState(opened, AccountState.Open));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(opened, AccountState.Dormant));
        await OnDay(4);
        await TheBooksAgree();
        foreach (var account in new[] { never, used, opened })
        {
            await WriteBalance(account, $"UnusedSince = '{Day(4)}'");
        }

        await DifferWithAGlAccountThatAgrees(
            await Differs(never, "unusedSince", 0m, 0m), await Differs(used, "unusedSince", 90m, 90m), await Differs(opened, "unusedSince", 100m, 100m));
        Assert.That(
            (await Compare()).Accounts.Select(its => (its.Number, its.Figures!.UnusedSince, its.Figures.RecordsUnusedSince)),
            Is.EqualTo(new[] { (never, Day(4), Day(1)), (used, Day(4), Day(2)), (opened, Day(4), Day(3)) }));

        await WriteBalance(never, $"UnusedSince = '{Day(1)}'");
        await WriteBalance(used, $"UnusedSince = '{Day(2)}'");
        await WriteBalance(opened, $"UnusedSince = '{Day(3)}'");
        await TheBooksAgree();
    }

    [Test]
    public async Task No_more_than_100_accounts_are_given_with_the_number_of_all()
    {
        await ACore();
        var content = new AccountContent(await Customer(), await Product(under: Deposits1));
        for (var n = 0; n < 101; n++)
        {
            await Account(content);
        }

        await Write("UPDATE core.AccountBalance SET KeptBalance = KeptBalance + 0.01");

        var comparison = await Compare();

        Assert.That(GlText(comparison), Is.EqualTo(new[] { "2010-NZD: 101 accounts, 1.01 - 0.00 = 1.01 NZD, differs" }));
        Assert.That(comparison.DifferingAccounts, Is.EqualTo(101));
        await using var context = Context();
        Assert.That(comparison.Accounts.Select(its => its.Id.Value), Is.EqualTo(context.Accounts.Select(its => its.AccountId).OrderBy(id => id).Take(100)));

        await Write("UPDATE core.AccountBalance SET KeptBalance = 0");
        await TheBooksAgree();
    }

    [Test]
    public async Task Every_answer_during_business_is_of_one_moment()
    {
        await ACore();
        var (first, second) = (await AccountWith(200m), await AccountWith(200m));
        var business = Task.Run(async () =>
        {
            for (var n = 0; n < 100; n++)
            {
                await Posted(Credit(first, NzdOf(1m), Cash1));
                await Posted(Transfer(first, second, NzdOf(1m)));
            }
        });

        var answers = new List<SubledgerComparison>();
        while (!business.IsCompleted || answers.Count == 0)
        {
            answers.Add(await Compare());
        }

        await business;
        Assert.That(answers.Select(answer => answer.Agrees), Is.All.True);
        Assert.That(GlText(await Compare()), Is.EqualTo(new[] { "2010-NZD: 2 accounts, 500.00 - 500.00 = 0.00 NZD" }));
    }

    [Test]
    public async Task It_does_not_wait_for_a_credit_that_is_held_open()
    {
        await ACore();
        var account = await AccountWith(100m);
        Task<AccountPostingOutcome> credit;
        await using (var held = await HeldBalance.AfterThePosting(Database, account))
        {
            credit = Credit(account, NzdOf(50m), Cash1, lockTimeout: Patient);
            await held.UntilWaiting(1, credit);

            Assert.That(GlText(await Compare(Brief)), Is.EqualTo(new[] { "2010-NZD: 1 accounts, 100.00 - 100.00 = 0.00 NZD" }));
        }

        await Posted(credit);
        Assert.That(GlText(await Compare()), Is.EqualTo(new[] { "2010-NZD: 1 accounts, 150.00 - 150.00 = 0.00 NZD" }));
    }

    [Test]
    public async Task In_a_picture_of_its_caller_it_is_of_the_moment_of_the_first_read()
    {
        await ACore();
        var account = await AccountWith(100m);

        var (before, after) = await Transactions().Picture(
            async (picture, token) =>
            {
                var first = await Comparing().Compare(picture, token);
                await Posted(Credit(account, NzdOf(1m), Cash1));
                return (first, await Comparing().Compare(picture, token));
            },
            CancellationToken.None);

        Assert.That(GlText(after), Is.EqualTo(GlText(before)));
        Assert.That(after.Agrees, Is.True);
    }

    [Test]
    public async Task It_answers_whatever_the_state_of_the_business_date()
    {
        await ACore();
        await AccountWith(100m);
        await StartAlone();

        Assert.That(GlText(await Compare()), Is.EqualTo(new[] { "2010-NZD: 1 accounts, 100.00 - 100.00 = 0.00 NZD" }));
    }

    [Test]
    public async Task A_core_with_no_business_date_has_nothing_to_compare_and_agrees()
    {
        await Empty();

        Assert.That((await Compare()).GlAccounts, Is.Empty);
        await TheBooksAgree();
    }
}
