using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL7 R7, CL4 R5 and MG1 R9: the lines of an account, by the account id alone. The accounts are of the test's own making.</summary>
public sealed class AccountLinesTests : PostingFixture
{
    private static readonly AccountId Account = AccountId.Of(7001);

    private static Task<IReadOnlyList<AccountLine>> Read(ModuleTransaction transaction, AccountId account, long after, int atMost = 100) =>
        new AccountLines().Read(transaction, account, after, atMost, CancellationToken.None);

    private Task<IReadOnlyList<AccountLine>> Read(AccountId account, long after, int atMost = 100) =>
        Transactions().Picture((transaction, _) => Read(transaction, account, after, atMost), CancellationToken.None);

    private async Task<long[]> Numbers(AccountId account, long after, int atMost = 100) => [.. (await Read(account, after, atMost)).Select(line => line.LineNumber.Value)];

    /// <summary>
    /// Three postings that name 7001, with one that names 7002 between them: a credit of 100.00, a debit of 30.00 a minute later, and a
    /// credit of 5.00. Gives those of 7001 as they were asked for and as they were posted.
    /// </summary>
    private async Task<(PostingAsked Asked, PostingOutcome.Posted Posted)[]> ThreePostings()
    {
        var (cash, deposits) = (await Cash(), await Deposits());
        var first = Asked(Debit(cash, 100m), CreditOf(deposits, 100m, 7001, 1)) with { Narrative = Narrative.Of("Paid in") };
        var second = Asked(PostingLine.Of(deposits, Side.Debit, Money.Of(30m, Nzd), Account, LineNumber.Of(2)), Credit(cash, 30m));
        var third = Asked(Debit(cash, 5m), CreditOf(deposits, 5m, 7001, 3));
        var posted = new List<PostingOutcome.Posted> { await Posted(first) };
        Clock.Advance(TimeSpan.FromMinutes(1));
        posted.Add(await Posted(second));
        await Posted(Asked(Debit(cash, 7m), CreditOf(deposits, 7m, 7002, 1)));
        posted.Add(await Posted(third));
        return [(first, posted[0]), (second, posted[1]), (third, posted[2])];
    }

    [Test]
    public async Task The_lines_of_an_account_are_read_in_the_order_of_their_numbers_with_what_their_postings_say()
    {
        await InFastForwardWithMadeUpAccounts();
        var postings = await ThreePostings();
        AccountLine Line(int at, long number, Side side, decimal amount, DateTimeOffset recordedAt) => new(
            LineNumber.Of(number), side, Money.Of(amount, Nzd), postings[at].Posted.PostingId, side == Side.Credit ? 2 : 1, postings[at].Asked.Reference, postings[at].Asked.Kind, First, First, recordedAt, postings[at].Asked.Narrative, null);

        Assert.That(await Read(Account, 0), Is.EqualTo(new[]
        {
            Line(0, 1, Side.Credit, 100m, Afternoon),
            Line(1, 2, Side.Debit, 30m, Afternoon.AddMinutes(1)),
            Line(2, 3, Side.Credit, 5m, Afternoon.AddMinutes(1)),
        }));
    }

    [Test]
    public async Task A_back_dated_line_is_the_last_of_its_account_and_says_both_of_its_dates()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());
        await Posted(Asked(Debit(cash, 1m), CreditOf(deposits, 1m, 7001, 1)));
        await OnDay(3);
        await Posted(Asked(Debit(cash, 2m), CreditOf(deposits, 2m, 7001, 2)) with { ValueDate = Day(1) });

        Assert.That(
            (await Read(Account, 0)).Select(line => (line.LineNumber.Value, line.BookingDate, line.ValueDate)),
            Is.EqualTo(new[] { (1L, Day(1), Day(1)), (2L, Day(3), Day(1)) }));
    }

    [Test]
    public async Task The_lines_after_a_line_number_are_read_and_no_more_than_was_asked_for()
    {
        await InFastForwardWithMadeUpAccounts();
        await ThreePostings();

        Assert.That(await Numbers(Account, 1), Is.EqualTo(new[] { 2, 3 }));
        Assert.That(await Numbers(Account, 3), Is.Empty);
        Assert.That(await Numbers(Account, 9), Is.Empty);
        Assert.That(await Numbers(Account, 0, atMost: 2), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(await Numbers(AccountId.Of(7002), 0), Is.EqualTo(new[] { 1 }));
        Assert.That(await Numbers(AccountId.Of(7003), 0), Is.Empty, "an account that no line names");
    }

    [Test]
    public async Task The_line_of_a_reversal_names_the_posting_that_it_reverses_and_leaves_the_line_of_that_one_as_it_was()
    {
        await InFastForwardWithMadeUpAccounts();
        var second = (await ThreePostings())[1];
        var before = await Read(Account, 0);
        await Close(First);
        var asked = Reversal(second.Posted.PostingId, (1, 4));

        var reversed = await Reversed(asked);

        var after = await Read(Account, 0);
        Assert.That(after.Take(3), Is.EqualTo(before));
        Assert.That(after.Skip(3), Is.EqualTo(new[]
        {
            new AccountLine(
                LineNumber.Of(4), Side.Credit, Money.Of(30m, Nzd), reversed.PostingId, 1, asked.Reference, PostingKind.Movement, First.AddDays(1), First, Clock.GetUtcNow(), null, second.Posted.PostingId),
        }));
    }

    [Test]
    public async Task The_lines_that_a_picture_reads_are_of_its_moment()
    {
        await InFastForwardWithMadeUpAccounts();
        var (cash, deposits) = (await Cash(), await Deposits());
        await Posted(Asked(Debit(cash, 100m), CreditOf(deposits, 100m, 7001, 1)));

        var (before, after) = await Transactions().Picture(
            async (transaction, _) =>
            {
                var first = await Read(transaction, Account, 0);
                await Posted(Asked(Debit(cash, 5m), CreditOf(deposits, 5m, 7001, 2)));
                return (first, await Read(transaction, Account, 0));
            },
            CancellationToken.None);

        Assert.That(before, Has.Count.EqualTo(1));
        Assert.That(after, Is.EqualTo(before));
        Assert.That(await Numbers(Account, 0), Is.EqualTo(new[] { 1, 2 }));
    }

    [TestCase(-1L, 1)]
    [TestCase(0L, 0)]
    public async Task A_line_number_below_zero_and_a_most_below_one_are_mistakes_of_the_caller(long after, int atMost)
    {
        await OnTheSharedDatabase();

        Assert.That(() => Read(Account, after, atMost), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }
}
