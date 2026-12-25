using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>PE6 R5: the sums of many accounts by value date, as the books stand. The accounts are of the test's own making.</summary>
public sealed class ManyAccountSumsTests : PostingFixture
{
    private const long A = 7001;
    private const long B = 7002;
    private const long Nobody = 7003;

    private ManyAccountSumsReading Sums => new(LedgerStore.Contexts(Database.Core));

    private static KeptAccount Kept(long account, Currency? currency = null) => new(AccountId.Of(account), currency ?? Nzd);

    private async Task<IReadOnlyList<string>> Read(BusinessDate upTo, params KeptAccount[] accounts) => Text(await Sums.Read(accounts, upTo, CancellationToken.None));

    /// <summary>What the read gives, written out: the account, its sums up to the value date, and those of each later one.</summary>
    private static IReadOnlyList<string> Text(IReadOnlyList<AccountSumsByValueDate> read) =>
        [.. read.Select(its => string.Join(", ", its.Later.Select(day => $"{day.ValueDate} {Text(day.Sums)}").Prepend($"{its.Account}: {Text(its.UpToTheDate)}")))];

    private static string Text(AccountSums sums) => $"-{sums.Debits} +{sums.Credits}";

    private static string Of(decimal debits, decimal credits, Currency? currency = null) => $"-{Money.Of(debits, currency ?? Nzd)} +{Money.Of(credits, currency ?? Nzd)}";

    private static string On(int day, decimal debits, decimal credits) => $"{Day(day)} {Of(debits, credits)}";

    private static PostingLine DebitOf(GlAccountNumber deposits, decimal amount, long account, long lineNumber) =>
        PostingLine.Of(deposits, Side.Debit, Money.Of(amount, Nzd), AccountId.Of(account), LineNumber.Of(lineNumber));

    /// <summary>
    /// The month of PE2, "A month of one account, by hand", for A, with its interest payment on day 31, and on day 35 a credit of 1,000.00 with the value date of
    /// day 10. B is credited 5.00 on day 9.
    /// </summary>
    private async Task<(GlAccountNumber Cash, GlAccountNumber Deposits)> TheMonth()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());
        await Posted(Asked(Debit(cash, 1940.71m), CreditOf(deposits, 1940.71m, A, 1)));
        await OnDay(9);
        await Posted(Asked(Debit(cash, 5m), CreditOf(deposits, 5m, B, 1)));
        await OnDay(10);
        await Posted(Asked(DebitOf(deposits, 808.55m, A, 2), Credit(cash, 808.55m)));
        await OnDay(22);
        await Posted(Asked(Debit(cash, 1504.60m), CreditOf(deposits, 1504.60m, A, 3)));
        await OnDay(25);
        await Posted(Asked(DebitOf(deposits, 305.84m, A, 4), Credit(cash, 305.84m)));
        await OnDay(31);
        await Posted(Asked(Debit(cash, 5.29m), CreditOf(deposits, 5.29m, A, 5)));
        await OnDay(35);
        await Posted(Asked(Debit(cash, 1000m), CreditOf(deposits, 1000m, A, 6)) with { ValueDate = Day(10) });
        return (cash, deposits);
    }

    [Test]
    public async Task Each_account_has_its_sums_up_to_the_value_date_and_those_of_each_later_one()
    {
        await TheMonth();

        Assert.That(
            await Read(Day(9), Kept(A), Kept(B), Kept(Nobody)),
            Is.EqualTo(new[]
            {
                $"{A}: {Of(0m, 1940.71m)}, {On(10, 808.55m, 1000m)}, {On(22, 0m, 1504.60m)}, {On(25, 305.84m, 0m)}, {On(31, 0m, 5.29m)}",
                $"{B}: {Of(0m, 5m)}",
                $"{Nobody}: {Of(0m, 0m)}",
            }));
        Assert.That(await Read(Day(0), Kept(B)), Is.EqualTo(new[] { $"{B}: {Of(0m, 0m)}, {On(9, 0m, 5m)}" }), "a value date before every line");
        Assert.That(await Read(Day(35), Kept(A)), Is.EqualTo(new[] { $"{A}: {Of(1114.39m, 4450.60m)}" }), "one after the last");
        Assert.That(await Read(Day(9), Kept(Nobody, Jpy)), Is.EqualTo(new[] { $"{Nobody}: {Of(0m, 0m, Jpy)}" }), "in the currency that was given");
    }

    [Test]
    public async Task For_each_day_they_add_up_to_what_the_read_of_one_account_gives()
    {
        await TheMonth();
        var one = new AccountSumsReading(LedgerStore.Contexts(Database.Core), Reading);

        var its = (await Sums.Read([Kept(A)], Day(9), CancellationToken.None)).Single();

        for (var day = 9; day <= 35; day++)
        {
            var later = its.Later.Where(sums => sums.ValueDate <= Day(day)).ToList();
            var added = AccountSums.Of(
                later.Aggregate(its.UpToTheDate.Debits, (sum, at) => sum + at.Sums.Debits), later.Aggregate(its.UpToTheDate.Credits, (sum, at) => sum + at.Sums.Credits));
            Assert.That(await one.AsTheBooksStand(AccountId.Of(A), Nzd, Day(day), CancellationToken.None), Is.EqualTo(new AccountSumsAnswer.Found(added)), $"day {day}");
        }
    }

    [Test]
    public async Task A_list_that_is_no_list_of_accounts_is_a_mistake_of_the_caller()
    {
        await OnTheSharedDatabase();

        Assert.That(() => Read(Today, Kept(B), Kept(A)), NUnit.Framework.Throws.ArgumentException, "it is not in the ascending order of the ids");
        Assert.That(() => Read(Today, Kept(A), Kept(A)), NUnit.Framework.Throws.ArgumentException, "it has one id twice");
        Assert.That(() => Read(Today), NUnit.Framework.Throws.ArgumentException, "it is empty");
        Assert.That(() => Read(Today, [.. Enumerable.Range(1, 1_001).Select(id => Kept(id))]), NUnit.Framework.Throws.ArgumentException);
        Assert.That(await Read(Today, [.. Enumerable.Range(1, 1_000).Select(id => Kept(long.MaxValue - 1_000 + id))]), Has.Count.EqualTo(1_000));
    }

    [Test]
    public async Task A_line_of_an_account_in_another_currency_than_the_one_given_is_a_fault()
    {
        await TheMonth();

        Assert.That(() => Read(Day(9), Kept(A), Kept(B, Usd)), NUnit.Framework.Throws.InvalidOperationException.With.Message.Contains($"{B}"));
    }

    [Test]
    public async Task In_a_transaction_they_hold_what_that_transaction_wrote()
    {
        await InFastForwardWithMadeUpAccounts();
        var asked = Asked(Debit(await Cash(), 5m), CreditOf(await Deposits(), 5m, A, 1));
        await using var held = new HeldUseCase<IReadOnlyList<string>>(
            Transactions(),
            async (transaction, token) =>
            {
                Assert.That(await Engine().Post(transaction, asked, token), Is.InstanceOf<PostingOutcome.Posted>());
                return Text(await Sums.Read(transaction, [Kept(A)], Day(1), token));
            });

        Assert.That(await held.Gave(), Is.EqualTo(new[] { $"{A}: {Of(0m, 5m)}" }));
        Assert.That(await Read(Day(1), Kept(A)), Is.EqualTo(new[] { $"{A}: {Of(0m, 0m)}" }), "it is not committed");

        await held.End();
        Assert.That(await Read(Day(1), Kept(A)), Is.EqualTo(new[] { $"{A}: {Of(0m, 5m)}" }));
    }
}
