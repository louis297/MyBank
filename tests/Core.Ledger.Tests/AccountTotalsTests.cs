using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL6 R6 and PE5 R7: the lines of every account, added up. The accounts are of the test's own making, and the database too: the read is of all of it.</summary>
public sealed class AccountTotalsTests : PostingFixture
{
    private Task<IReadOnlyList<AccountTotal>> Read() => Transactions().Picture(new AccountTotalsReading().Read, CancellationToken.None);

    private static PostingLine DebitOf(GlAccountNumber deposits, decimal amount, long account, long lineNumber) =>
        PostingLine.Of(deposits, Side.Debit, Money.Of(amount, Nzd), AccountId.Of(account), LineNumber.Of(lineNumber));

    private static AccountTotal Total(long account, GlAccountNumber under, decimal debits, decimal credits, long lines, long last, BusinessDate? lastMovement = null) =>
        new(AccountId.Of(account), under, Money.Of(debits, Nzd), Money.Of(credits, Nzd), lines, LineNumber.Of(last), lastMovement ?? First);

    /// <summary>The account id 9 is credited with 5.00; 7 is credited with 100.00 and with 30.00, and debited with 20.00.</summary>
    private async Task<(GlAccountNumber Cash, GlAccountNumber Deposits, PostingOutcome.Posted First)> TwoAccounts()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());
        await Posted(Asked(Debit(cash, 5m), CreditOf(deposits, 5m, 9, 1)));
        var first = await Posted(Asked(Debit(cash, 100m), CreditOf(deposits, 100m, 7, 1)));
        await Posted(Asked(Debit(cash, 30m), CreditOf(deposits, 30m, 7, 2)));
        await Posted(Asked(DebitOf(deposits, 20m, 7, 3), Credit(cash, 20m)));
        return (cash, deposits, first);
    }

    [Test]
    public async Task Each_account_has_one_entry_by_the_order_of_the_account_ids()
    {
        var (_, deposits, first) = await TwoAccounts();

        Assert.That(await Read(), Is.EqualTo(new[] { Total(7, deposits, 20m, 130m, 3, 3), Total(9, deposits, 0m, 5m, 1, 1) }));

        await Reversed(Reversal(first.PostingId, (2, 4)));
        Assert.That((await Read())[0], Is.EqualTo(Total(7, deposits, 120m, 130m, 4, 4)));
    }

    [Test]
    public async Task An_account_that_lines_name_against_two_GL_accounts_has_two_entries()
    {
        var (cash, deposits, _) = await TwoAccounts();
        var savings = await Deposits();
        await Posted(Asked(Debit(cash, 1m), CreditOf(savings, 1m, 7, 4)));

        var its = (await Read()).Where(total => total.Account == AccountId.Of(7)).ToList();

        Assert.That(its, Is.EqualTo(new[] { Total(7, deposits, 20m, 130m, 3, 3), Total(7, savings, 0m, 1m, 1, 4) }.OrderBy(total => total.GlAccount.Value, StringComparer.Ordinal)));
    }

    /// <summary>PE5 R7: a movement that is no reversal, by its booking date and whatever its value date.</summary>
    [Test]
    public async Task The_last_movement_date_is_that_of_the_last_movement_that_is_no_reversal()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits, payable) = (await Cash(), await Deposits(), await Database.OpenGlAccount(GlAccountType.Liability, Nzd, clock: Clock));
        await OnDay(2);
        await Posted(Asked(Debit(cash, 40m), CreditOf(deposits, 40m, 7, 1)));
        await OnDay(3);
        var credit = await Posted(Asked(Debit(cash, 100m), CreditOf(deposits, 100m, 7, 2)) with { ValueDate = Day(1) });
        await OnDay(5);
        await Posted(Asked(Debit(payable, 3m), CreditOf(deposits, 3m, 7, 3)) with { Kind = PostingKind.Interest });
        await Posted(Asked(Debit(payable, 2m), CreditOf(deposits, 2m, 9, 1)) with { Kind = PostingKind.Interest });
        await Posted(Asked(DebitOf(deposits, 1m, 7, 4), Credit(payable, 1m)) with { Kind = PostingKind.Tax });
        await OnDay(6);
        await Reversed(Reversal(credit.PostingId, (2, 5)));

        var read = await Read();

        Assert.That(read[0], Is.EqualTo(Total(7, deposits, 101m, 143m, 5, 5, Day(3))));
        Assert.That(read[1], Is.EqualTo(Total(9, deposits, 0m, 2m, 1, 1) with { LastMovementOn = null }), "an interest payment alone");
    }

    [Test]
    public async Task With_no_line_that_names_an_account_there_is_no_entry()
    {
        await InFastForwardWithMadeUpAccounts();
        Assert.That(await Read(), Is.Empty);

        await Posted(Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m)));
        Assert.That(await Read(), Is.Empty);
    }

    [Test]
    public async Task In_a_picture_it_is_of_the_moment_of_the_first_read()
    {
        var (cash, deposits, _) = await TwoAccounts();

        var (before, after) = await Transactions().Picture(
            async (picture, token) =>
            {
                var first = await new AccountTotalsReading().Read(picture, token);
                await Posted(Asked(Debit(cash, 1m), CreditOf(deposits, 1m, 9, 2)));
                return (first, await new AccountTotalsReading().Read(picture, token));
            },
            CancellationToken.None);

        Assert.That(after, Is.EqualTo(before));
        Assert.That((await Read())[1], Is.EqualTo(Total(9, deposits, 0m, 6m, 2, 2)));
    }
}
