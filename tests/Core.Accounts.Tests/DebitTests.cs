using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL7 R12 to R15: a debit.</summary>
public sealed class DebitTests : AccountPostingFixture
{
    [Test]
    public async Task A_debit_is_a_posting_of_two_lines_and_may_take_all_that_the_account_holds()
    {
        await OnTheSharedDatabase();
        var (cash, deposits) = (await Cash(), await Deposits());
        var account = await AccountWith(NzdOf(100m), deposits, cash);

        var posting = await Posted(Debit(account, NzdOf(30m), cash, narrative: "Paid out"));

        Assert.That((posting.Kind, posting.AskedBy, posting.Narrative), Is.EqualTo((PostingKind.Movement, "local", Narrative.Of("Paid out"))));
        Assert.That(posting.Lines, Is.EqualTo(new[]
        {
            PostingLine.Of(deposits, Side.Debit, NzdOf(30m), await IdOf(account), LineNumber.Of(2)),
            PostingLine.Of(cash, Side.Credit, NzdOf(30m)),
        }));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(70m), 2)));
        Assert.That((await BalanceOf(cash), await BalanceOf(deposits)), Is.EqualTo((NzdOf(70m), NzdOf(70m))));
        Assert.That(PostingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Posted {posting.Id}, {posting.Reference}: a debit on {account}, booked on 2030-01-01 with the value date 2030-01-01, which local asked for."),
        }));

        await Posted(Debit(account, NzdOf(70m), cash));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(0m), 3)));
        await Refuses(Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(0m))), reference => Debit(account, NzdOf(0.01m), cash, reference), account);
    }

    [Test]
    public async Task A_debit_that_is_refused_leaves_nothing()
    {
        await OnTheSharedDatabase();
        var (cash, deposits, nobodysGl) = (await Cash(), await Deposits(), GlAccountNumber.Of("NOBODY"));
        var account = await AccountWith(NzdOf(100m), deposits, cash);
        var nobodys = AccountNumber.Of($"{account.Value[..^3]}001");

        await Refuses(Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(100m))), reference => Debit(account, NzdOf(100.01m), cash, reference), account);
        await Refuses(Refused(new AccountPostingRefusal.WrongCurrency(account, Nzd)), reference => Debit(account, Money.Of(1m, Usd), cash, reference), account);
        await Refuses(Refused(new AccountPostingRefusal.WrongCurrency(account, Nzd)), reference => Debit(account, Money.Of(500m, Usd), cash, reference), account);
        await Refuses(Refused(new AccountPostingRefusal.UnknownAccount(nobodys)), reference => Debit(nobodys, NzdOf(1m), cash, reference), account);
        await Refuses(RefusedByTheLedger(new RefusalReason.UnknownGlAccount(2, nobodysGl)), reference => Debit(account, NzdOf(1m), nobodysGl, reference), account);
        await Refuses(RefusedByTheLedger(new RefusalReason.MissingAccount(2)), reference => Debit(account, NzdOf(1m), deposits, reference), account);
    }

    [Test]
    public async Task The_read_of_an_account_gives_the_balance_that_its_postings_left()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        await Posted(Credit(account, NzdOf(500m), cash));
        await Posted(Debit(account, NzdOf(200m), cash));

        var balance = (await ReadAccount(account))!.Balance;

        Assert.That((balance.Kept, balance.Available, balance.LastLineNumber), Is.EqualTo((NzdOf(300m), NzdOf(300m), 2L)));
    }
}
