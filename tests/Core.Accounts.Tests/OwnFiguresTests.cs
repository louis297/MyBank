using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL6 R19: the figures of the random business, which stand beside those of the core.</summary>
public sealed class OwnFiguresTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly GlAccountNumber Cash = GlAccountNumber.Of("1010-NZD");
    private static readonly GlAccountNumber Deposits = GlAccountNumber.Of("2010-NZD");
    private static readonly AccountNumber Account = AccountNumber.Of("99-0001-0500007-000");

    private static readonly OwnLine[] ACredit = [new(Cash, Side.Debit, Nz(500m)), new(Deposits, Side.Credit, Nz(500m), Account)];
    private static readonly OwnLine[] ADebit = [new(Cash, Side.Credit, Nz(20m)), new(Deposits, Side.Debit, Nz(20m), Account)];

    private static Money Nz(decimal amount) => Money.Of(amount, Nzd);

    private static OwnFigures Figures()
    {
        var figures = new OwnFigures();
        figures.Opened(Cash, Nzd);
        figures.Opened(Deposits, Nzd);
        figures.Opened(Account, Deposits, Nzd);
        return figures;
    }

    [Test]
    public void What_was_posted_moves_the_account_and_each_GL_account_on_its_side()
    {
        var figures = Figures();

        figures.Posting(Told.Done, ACredit);
        figures.Posting(Told.Done, ADebit);

        Assert.That(figures.Accounts[Account].Balance, Is.EqualTo(Nz(480m)));
        Assert.That(figures.GlAccounts[Deposits], Is.EqualTo((Nz(20m), Nz(500m))));
        Assert.That(figures.GlAccounts[Cash], Is.EqualTo((Nz(500m), Nz(20m))));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void What_was_refused_or_done_before_moves_nothing(bool before)
    {
        var told = before ? Told.AlreadyDone : Told.Refused;
        var figures = Figures();
        figures.Posting(Told.Done, ACredit);

        figures.Posting(told, ACredit);
        figures.Hold(told, Account, null, Nz(20m));
        figures.Freeze(told, Account, null);
        figures.State(told, Account, AccountState.Dormant);

        var account = figures.Accounts[Account];
        Assert.That((account.Balance, account.OnHold, account.State, account.Freeze), Is.EqualTo((Nz(500m), Nz(0m), AccountState.Open, (AccountFreezeId?)null)));
        Assert.That(figures.GlAccounts[Deposits], Is.EqualTo((Nz(0m), Nz(500m))));
    }

    [Test]
    public void A_hold_an_account_freeze_and_a_state_are_in_place_until_they_are_not()
    {
        var figures = Figures();
        var account = figures.Accounts[Account];

        figures.Hold(Told.Done, Account, HoldId.Of(1), Nz(20m));
        figures.Hold(Told.Done, Account, HoldId.Of(2), Nz(5m));
        figures.Freeze(Told.Done, Account, AccountFreezeId.Of(7));
        figures.State(Told.Done, Account, AccountState.Dormant);
        Assert.That((account.OnHold, account.Freeze, account.State), Is.EqualTo((Nz(25m), AccountFreezeId.Of(7), AccountState.Dormant)));

        figures.Release(Told.Done, Account, HoldId.Of(1));
        figures.Lift(Told.Done, Account);
        figures.State(Told.Done, Account, AccountState.Open);
        Assert.That((account.OnHold, account.Freeze, account.State), Is.EqualTo((Nz(5m), (AccountFreezeId?)null, AccountState.Open)));
        Assert.That(account.Balance, Is.EqualTo(Nz(0m)));
    }
}
