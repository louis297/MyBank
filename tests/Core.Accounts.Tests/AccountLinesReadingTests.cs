using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL7 R19, and MG1 R9: the lines of an account with its balance, each with its place in its posting.</summary>
public sealed class AccountLinesReadingTests : AccountPostingFixture
{
    private Task<AccountWithLines?> Read(AccountNumber account, long after) =>
        new AccountLinesReading(Transactions(), new AccountLines()).Read(account, after, CancellationToken.None);

    private static IEnumerable<long> NumbersOf(AccountWithLines? account) => account!.Lines.Select(line => line.LineNumber.Value);

    [Test]
    public async Task An_account_that_no_posting_has_named_has_no_line()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount(currency: Usd);

        var read = (await Read(account, 0))!;

        Assert.That((read.Number, read.Currency, read.Balance), Is.EqualTo((account, Usd, HoldsNothing(Usd))));
        Assert.That(read.Lines, Is.Empty);
    }

    [Test]
    public async Task The_lines_of_an_account_are_read_after_a_line_number_with_the_balance_that_they_leave()
    {
        await OnTheSharedDatabase();
        var (account, another) = (await NewAccount(), await NewAccount());
        var credit = await Posted(Credit(account, NzdOf(500m), await Cash(), narrative: "Paid in"));
        var transfer = await Posted(Transfer(account, another, NzdOf(200m)));
        var before = (await Read(account, 0))!;
        var reversal = await Posted(Reverse(transfer.Id));

        var read = (await Read(account, 0))!;

        AccountLine[] lines =
        [
            Line(1, Side.Credit, 500m, credit, place: 2), Line(2, Side.Debit, 200m, transfer, place: 1), Line(3, Side.Credit, 200m, reversal, place: 1),
        ];
        Assert.That((read.Number, read.Currency, read.Balance), Is.EqualTo((account, Nzd, Holds(NzdOf(500m), 3))));
        Assert.That(read.Lines, Is.EqualTo(lines));
        Assert.That(read.Lines[2].Reverses, Is.EqualTo(transfer.Id));
        Assert.That((before.Balance, before.Lines[1]), Is.EqualTo((Holds(NzdOf(300m), 2), lines[1])), "a line never changes");

        Assert.That((await Read(account, 2))!.Lines, Is.EqualTo(lines[2..]));
        foreach (var after in new[] { 3, 9 })
        {
            var none = (await Read(account, after))!;
            Assert.That(none.Lines, Is.Empty);
            Assert.That(none.Balance, Is.EqualTo(Holds(NzdOf(500m), 3)));
        }

        AccountLine Line(long number, Side side, decimal amount, Posting posting, int place) => new(
            LineNumber.Of(number), side, NzdOf(amount), posting.Id, place, posting.Reference, posting.Kind, posting.BookingDate, posting.ValueDate, posting.RecordedAt, posting.Narrative, posting.Reverses);
    }

    [Test]
    public async Task A_line_is_given_with_its_place_in_its_posting_and_the_line_of_a_reversal_has_the_place_of_the_line_it_takes_back()
    {
        await OnTheSharedDatabase();
        var (cash, first, second) = (await Cash(), await NewAccount(), await NewAccount());
        var credit = await Posted(Credit(first, NzdOf(500m), cash));
        var debit = await Posted(Debit(first, NzdOf(20m), cash));
        var transfer = await Posted(Transfer(first, second, NzdOf(200m)));
        foreach (var posting in new[] { credit, debit, transfer })
        {
            await Posted(Reverse(posting.Id));
        }

        Assert.That((await Read(first, 0))!.Lines.Select(line => line.Place), Is.EqualTo(new[] { 2, 1, 1, 2, 1, 1 }));
        Assert.That((await Read(second, 0))!.Lines.Select(line => line.Place), Is.EqualTo(new[] { 2, 2 }));
    }

    [Test]
    public async Task No_more_than_100_lines_are_read_at_once()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        for (var n = 0; n < 101; n++)
        {
            await Posted(Credit(account, NzdOf(1m), cash));
        }

        var (first, second) = (await Read(account, 0), await Read(account, 100));

        Assert.That(NumbersOf(first), Is.EqualTo(Enumerable.Range(1, 100)));
        Assert.That(first!.Balance, Is.EqualTo(Holds(NzdOf(101m), 101)), "the reader is told that there are more");
        Assert.That(NumbersOf(second), Is.EqualTo(new[] { 101 }));
    }

    [Test]
    public async Task The_lines_and_the_balance_are_of_one_moment()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        var credits = Task.Run(async () =>
        {
            for (var n = 0; n < 50; n++)
            {
                await Posted(Credit(account, NzdOf(1m), cash));
            }
        });

        var reads = 0;
        while (!credits.IsCompleted)
        {
            var read = (await Read(account, 0))!;
            reads++;
            Assert.That(NumbersOf(read), Is.EqualTo(Enumerable.Range(1, (int)read.Balance.LastLineNumber)));
            Assert.That(read.Balance.Kept, Is.EqualTo(NzdOf(read.Lines.Sum(line => line.Amount.Amount))));
        }

        await credits;
        Assert.That(reads, Is.GreaterThan(1));
        Assert.That((await Read(account, 0))!.Lines, Has.Count.EqualTo(50));
    }

    [Test]
    public async Task An_account_number_that_no_account_has_is_unknown()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();

        Assert.That(await Read(AccountNumber.Of($"{account.Value[..^3]}001"), 0), Is.Null);
    }

    [Test]
    public async Task The_reads_of_an_account_answer_while_the_core_takes_no_business()
    {
        await InFastForward();
        var account = await AccountWith(NzdOf(100m));
        await StartAlone();

        Assert.That(NumbersOf(await Read(account, 0)), Is.EqualTo(new[] { 1 }));
        Assert.That((await ReadAccount(account))?.Balance, Is.EqualTo(Holds(NzdOf(100m), 1)));
    }

    [Test]
    public async Task A_line_number_below_zero_is_a_mistake_of_the_caller()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();

        Assert.That(() => Read(account, -1), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }
}
