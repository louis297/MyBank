using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Ledger.Tests;

/// <summary>PE6 R4, with R1 for its index: the back-dated lines of a business date. The accounts are of the test's own making.</summary>
public sealed class BackDatedLinesTests : PostingFixture
{
    private const long A = 7001;
    private const long B = 7002;
    private const long C = 7003;

    private BackDatedLinesReading Lines => new(LedgerStore.Contexts(Database.Core));

    /// <summary>What the read gives, written out: the account, and for each value date the debits and the credits.</summary>
    private async Task<IReadOnlyList<string>> Read(BusinessDate date, long? after = null, int size = 1_000) =>
        Text(await Lines.Read(date, after is { } id ? AccountId.Of(id) : null, size, CancellationToken.None));

    /// <summary>What the read of a list of accounts gives, written out in the same way.</summary>
    private async Task<IReadOnlyList<string>> ReadOf(BusinessDate date, params long[] accounts) =>
        Done(await Transactions().RecordOnce(
            async (transaction, token) => Text(await Lines.ReadOf(transaction, date, [.. accounts.Select(AccountId.Of)], token)), CancellationToken.None));

    private static IReadOnlyList<string> Text(IReadOnlyList<BackDatedLines> read) =>
        [.. read.Select(its => $"{its.Account}: {string.Join(", ", its.ByValueDate.Select(day => $"{day.ValueDate} -{day.Sums.Debits} +{day.Sums.Credits}"))}")];

    private static string On(int day, decimal debits, decimal credits) => $"{Day(day)} -{Money.Of(debits, Nzd)} +{Money.Of(credits, Nzd)}";

    private Task<bool> Any(BusinessDate date, long account) => Lines.Any(date, AccountId.Of(account), CancellationToken.None);

    private static PostingLine DebitOf(GlAccountNumber deposits, decimal amount, long account, long lineNumber) =>
        PostingLine.Of(deposits, Side.Debit, Money.Of(amount, Nzd), AccountId.Of(account), LineNumber.Of(lineNumber));

    /// <summary>
    /// On day 5 a credit of 40.00 for A. On day 19 a credit of 1.00 for A with the value date of day 15. On day 20, for A: a credit of 100.00 and a debit of 30.00
    /// with the value date of day 15, a credit of 50.00 with that of day 18, and a transfer of 20.00 to C with that of day 12; and for B a credit with none.
    /// </summary>
    private async Task<(GlAccountNumber Cash, GlAccountNumber Deposits, PostingOutcome.Posted OnDay5, PostingOutcome.Posted OfB)> TheStory()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());
        await OnDay(5);
        var onDay5 = await Posted(Asked(Debit(cash, 40m), CreditOf(deposits, 40m, A, 1)));
        await OnDay(19);
        await Posted(Asked(Debit(cash, 1m), CreditOf(deposits, 1m, A, 2)) with { ValueDate = Day(15) });
        await OnDay(20);
        await Posted(Asked(Debit(cash, 100m), CreditOf(deposits, 100m, A, 3)) with { ValueDate = Day(15) });
        await Posted(Asked(DebitOf(deposits, 30m, A, 4), Credit(cash, 30m)) with { ValueDate = Day(15) });
        await Posted(Asked(Debit(cash, 50m), CreditOf(deposits, 50m, A, 5)) with { ValueDate = Day(18) });
        var ofB = await Posted(Asked(Debit(cash, 7m), CreditOf(deposits, 7m, B, 1)));
        await Posted(Asked(DebitOf(deposits, 20m, A, 6), CreditOf(deposits, 20m, C, 1)) with { ValueDate = Day(12) });
        return (cash, deposits, onDay5, ofB);
    }

    [Test]
    public async Task The_postings_have_an_index_by_booking_date_and_value_date()
    {
        await Empty();

        Assert.That(
            await Scalar(
                Database.Owner,
                "SELECT STRING_AGG(c.name, ', ') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.indexes AS i JOIN sys.index_columns AS ic ON ic.object_id = i.object_id " +
                "AND ic.index_id = i.index_id JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id " +
                "WHERE i.object_id = OBJECT_ID(N'core.Posting') AND i.name = N'IX_Posting_BookingDate_ValueDate'"),
            Is.EqualTo("BookingDate, ValueDate"));
    }

    [Test]
    public async Task An_account_is_given_with_its_lines_of_each_earlier_value_date()
    {
        await TheStory();

        Assert.That(
            await Read(Day(20)),
            Is.EqualTo(new[] { $"{A}: {On(12, 20m, 0m)}, {On(15, 30m, 100m)}, {On(18, 0m, 50m)}", $"{C}: {On(12, 0m, 20m)}" }));
        Assert.That(await Read(Day(19)), Is.EqualTo(new[] { $"{A}: {On(15, 0m, 1m)}" }), "another date has its own");
        Assert.That(await Read(Day(5)), Is.Empty, "its lines count from that date");
        Assert.That(await Read(Day(7)), Is.Empty, "nothing was booked on it");
        Assert.That(await Read(Day(21)), Is.Empty, "the core has not had it");
    }

    [Test]
    public async Task Whether_one_account_has_any()
    {
        await TheStory();

        Assert.That((await Any(Day(20), A), await Any(Day(20), C)), Is.EqualTo((true, true)));
        Assert.That(await Any(Day(20), B), Is.False, "its line counts from the business date");
        Assert.That(await Any(Day(20), 7004), Is.False, "nobody has the id");
        Assert.That((await Any(Day(19), A), await Any(Day(19), C)), Is.EqualTo((true, false)));
    }

    [Test]
    public async Task A_reversal_of_an_earlier_posting_is_one_and_that_of_a_posting_of_the_date_is_not()
    {
        var (_, _, onDay5, ofB) = await TheStory();
        await OnDay(21);
        await Reversed(Reversal(onDay5.PostingId, (2, 7)));
        var today = await Posted(Asked(Debit(await Cash(), 9m), CreditOf(await Deposits(), 9m, C, 2)));
        await Reversed(Reversal(today.PostingId, (2, 3)));

        Assert.That(await Read(Day(21)), Is.EqualTo(new[] { $"{A}: {On(5, 40m, 0m)}" }));

        await Reversed(Reversal(ofB.PostingId, (2, 2)));
        Assert.That(await Read(Day(21)), Is.EqualTo(new[] { $"{A}: {On(5, 40m, 0m)}", $"{B}: {On(20, 7m, 0m)}" }));
    }

    [Test]
    public async Task A_GL_posting_with_an_earlier_value_date_names_no_account()
    {
        await InFastForwardWithMadeUpAccounts();
        await OnDay(3);
        await Posted(Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m)) with { ValueDate = Day(1) });

        Assert.That(await Read(Day(3)), Is.Empty);
    }

    [Test]
    public async Task They_are_read_a_page_of_accounts_at_a_time()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());
        await OnDay(3);
        foreach (var account in Enumerable.Range(7001, 5).Reverse())
        {
            await Posted(Asked(Debit(cash, 1m), CreditOf(deposits, 1m, account, 1)) with { ValueDate = Day(1) });
            await Posted(Asked(Debit(cash, 2m), CreditOf(deposits, 2m, account, 2)) with { ValueDate = Day(2) });
        }

        var (first, second, third) = (await Read(Day(3), size: 2), await Read(Day(3), after: 7002, size: 2), await Read(Day(3), after: 7004, size: 2));

        Assert.That(first, Is.EqualTo(new[] { Its(7001), Its(7002) }));
        Assert.That(second, Is.EqualTo(new[] { Its(7003), Its(7004) }));
        Assert.That(third, Is.EqualTo(new[] { Its(7005) }));
        Assert.That(await Read(Day(3), after: 7005, size: 2), Is.Empty);

        static string Its(long account) => $"{account}: {On(1, 0m, 1m)}, {On(2, 0m, 2m)}";
    }

    [Test]
    public async Task Those_of_a_list_of_accounts_are_given()
    {
        await TheStory();

        Assert.That(await ReadOf(Day(20), 7004, B, A), Is.EqualTo(new[] { $"{A}: {On(12, 20m, 0m)}, {On(15, 30m, 100m)}, {On(18, 0m, 50m)}" }));
        Assert.That(await ReadOf(Day(20), C, A), Is.EqualTo(await Read(Day(20))));
        Assert.That(await ReadOf(Day(19), A, C), Is.EqualTo(new[] { $"{A}: {On(15, 0m, 1m)}" }), "another date has its own");
        Assert.That(await ReadOf(Day(20)), Is.Empty, "no account was asked for");
    }

    [Test]
    public async Task A_list_has_1000_accounts_at_most()
    {
        await OnTheSharedDatabase();

        Assert.That(await ReadOf(Today, [.. Enumerable.Range(1, 1_000)]), Is.Empty);
        Assert.That(() => ReadOf(Today, [.. Enumerable.Range(1, 1_001)]), NUnit.Framework.Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [TestCase(0)]
    [TestCase(1_001)]
    public async Task A_page_is_1_to_1000_accounts(int size)
    {
        await OnTheSharedDatabase();

        Assert.That(() => Lines.Read(Today, null, size, CancellationToken.None), NUnit.Framework.Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public async Task In_a_transaction_it_sees_what_that_transaction_wrote()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());
        await OnDay(3);
        var asked = Asked(Debit(cash, 5m), CreditOf(deposits, 5m, A, 1)) with { ValueDate = Day(2) };
        await using var held = new HeldUseCase<(IReadOnlyList<string> Page, IReadOnlyList<string> Listed, bool Any)>(
            Transactions(),
            async (transaction, token) =>
            {
                Assert.That(await Engine().Post(transaction, asked, token), Is.InstanceOf<PostingOutcome.Posted>());
                return (Text(await Lines.Read(transaction, Day(3), null, 1, token)), Text(await Lines.ReadOf(transaction, Day(3), [AccountId.Of(A)], token)), await Lines.Any(transaction, Day(3), AccountId.Of(A), token));
            });

        var (page, listed, any) = await held.Gave();

        Assert.That(page, Is.EqualTo(new[] { $"{A}: {On(2, 0m, 5m)}" }));
        Assert.That(listed, Is.EqualTo(page));
        Assert.That(any, Is.True);
        Assert.That(await Read(Day(3)), Is.Empty, "it is not committed");
        Assert.That(await Any(Day(3), A), Is.False);

        await held.End();
        Assert.That(await Read(Day(3)), Is.EqualTo(page));
    }

    [Test]
    public async Task Lines_of_one_account_in_two_currencies_are_a_fault()
    {
        await InFastForward("NZD", "USD");
        WroteWrongRows = true;
        var (cash, dollars, deposits) = (await Cash(), await Cash(Usd), await Deposits());
        var ofDollars = await Database.OpenGlAccount(GlAccountType.Liability, Usd, hasSubledger: true, clock: Clock);
        await OnDay(3);
        await Posted(Asked(Debit(cash, 5m), CreditOf(deposits, 5m, A, 1)) with { ValueDate = Day(2) });
        await Database.WritePosting(
            Day(3), Debit(dollars, 5m, Usd), PostingLine.Of(ofDollars, Side.Credit, Money.Of(5m, Usd), AccountId.Of(A), LineNumber.Of(2)));
        Assert.That(await Read(Day(3)), Has.Count.EqualTo(1), "the second counts from the business date");
        await Scalar(Database.Owner, $"UPDATE core.Posting SET ValueDate = '{Day(2)}' WHERE AskedBy = N'test'");

        Assert.That(() => Read(Day(3)), NUnit.Framework.Throws.InvalidOperationException.With.Message.Contains($"{A}"));
    }
}
