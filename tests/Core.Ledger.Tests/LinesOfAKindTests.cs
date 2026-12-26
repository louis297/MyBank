using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>PE4 R7: the lines of a GL account of one posting kind.</summary>
public sealed class LinesOfAKindTests : PostingFixture
{
    [Test]
    public async Task The_lines_of_one_kind_are_added_up_by_side_and_those_of_another_are_left_out()
    {
        await InFastForward("NZD");
        var (cash, taxPayable) = (await Cash(), await TaxPayable());
        await Tax(cash, taxPayable, 0.93m);
        await Close(First);
        await Tax(cash, taxPayable, 2.38m);
        await Posted(Asked(Debit(taxPayable, 3m), Credit(cash, 3m)));

        Assert.That(await Sums(taxPayable, PostingKind.Tax), Is.EqualTo((0m, 3.31m)));
        Assert.That(await Sums(taxPayable, PostingKind.Movement), Is.EqualTo((3m, 0m)));
        Assert.That(await Sums(taxPayable, PostingKind.Interest), Is.EqualTo((0m, 0m)));
        Assert.That(await Sums(cash, PostingKind.Tax), Is.EqualTo((3.31m, 0m)));
        Assert.That((await Lines(taxPayable, PostingKind.Tax))!.Account, Is.EqualTo(await Chart.Read(taxPayable, CancellationToken.None)));
    }

    [Test]
    public async Task With_dates_they_are_those_of_the_postings_that_were_booked_from_the_first_to_the_last()
    {
        await InFastForward("NZD");
        var (cash, taxPayable, second) = (await Cash(), await TaxPayable(), First.AddDays(1));
        await Tax(cash, taxPayable, 0.93m);
        await Close(First);
        await Tax(cash, taxPayable, 2.38m);

        Assert.That(await Sums(taxPayable, PostingKind.Tax, (First, First)), Is.EqualTo((0m, 0.93m)));
        Assert.That(await Sums(taxPayable, PostingKind.Tax, (second, second)), Is.EqualTo((0m, 2.38m)));
        Assert.That(await Sums(taxPayable, PostingKind.Tax, (First, second)), Is.EqualTo((0m, 3.31m)));
        Assert.That(await Sums(taxPayable, PostingKind.Tax, (First.AddDays(-30), First.AddDays(-1))), Is.EqualTo((0m, 0m)), "before the first business date");
        Assert.That(await Sums(taxPayable, PostingKind.Tax, (First.AddDays(2), First.AddDays(40))), Is.EqualTo((0m, 0m)), "dates that have not come");
    }

    [Test]
    public async Task A_posting_counts_by_its_booking_date_and_not_by_its_value_date()
    {
        await InFastForward("NZD");
        var (cash, taxPayable) = (await Cash(), await TaxPayable());
        await Close(First);
        await Posted(Asked(Debit(cash, 1m), Credit(taxPayable, 1m)) with { Kind = PostingKind.Tax, ValueDate = First });

        Assert.That(await Sums(taxPayable, PostingKind.Tax, (First, First)), Is.EqualTo((0m, 0m)));
        Assert.That(await Sums(taxPayable, PostingKind.Tax, (First.AddDays(1), First.AddDays(1))), Is.EqualTo((0m, 1m)));
    }

    [Test]
    public async Task A_GL_account_with_no_line_has_sums_of_zero_in_its_currency_and_a_number_that_the_chart_does_not_have_is_unknown()
    {
        await OnTheSharedDatabase();

        var none = await Lines(await Cash(Jpy), PostingKind.Tax);
        Assert.That((none?.Debits, none?.Credits), Is.EqualTo(((Money?)Money.Zero(Jpy), (Money?)Money.Zero(Jpy))));
        Assert.That(await Lines(LedgerFixtures.GlAccountNumber(), PostingKind.Tax), Is.Null);
    }

    [Test]
    public async Task A_first_date_after_the_last_is_a_mistake_of_the_caller()
    {
        await OnTheSharedDatabase();
        var cash = await Cash();

        Assert.That(() => Lines(cash, PostingKind.Tax, (Today.AddDays(1), Today)), Throws.ArgumentException);
    }

    [Test]
    public async Task In_a_transaction_of_its_caller_it_sees_what_that_posted_and_on_its_own_it_does_not()
    {
        await OnTheSharedDatabase();
        var (cash, taxPayable) = (await Cash(), await TaxPayable());

        var (inside, outside) = Done(await Transactions().RecordOnce(
            async (transaction, token) =>
            {
                await Engine().Post(transaction, Asked(Debit(cash, 1m), Credit(taxPayable, 1m)) with { Kind = PostingKind.Tax }, token);
                return (await OfAKind.Read(transaction, taxPayable, PostingKind.Tax, null, token), await Lines(taxPayable, PostingKind.Tax));
            },
            CancellationToken.None));

        Assert.That(inside?.Credits, Is.EqualTo(Money.Of(1m, Nzd)));
        Assert.That(outside?.Credits, Is.EqualTo(Money.Zero(Nzd)));
        Assert.That(await Sums(taxPayable, PostingKind.Tax), Is.EqualTo((0m, 1m)));
    }

    private Task<GlAccountNumber> TaxPayable() => Database.OpenGlAccount(GlAccountType.Liability, Nzd, clock: Clock);

    /// <summary>Posts an amount of the kind tax, from one GL account to the other.</summary>
    private Task Tax(GlAccountNumber from, GlAccountNumber taxPayable, decimal amount) =>
        Posted(Asked(Debit(from, amount), Credit(taxPayable, amount)) with { Kind = PostingKind.Tax });

    private LinesOfAKindReading OfAKind => new(LedgerStore.Contexts(Database.Core));

    private Task<LinesOfAKind?> Lines(GlAccountNumber number, PostingKind kind, (BusinessDate First, BusinessDate Last)? booked = null) =>
        OfAKind.Read(number, kind, booked, CancellationToken.None);

    /// <summary>The debits and the credits, or null when the chart does not have the GL account.</summary>
    private async Task<(decimal Debits, decimal Credits)?> Sums(GlAccountNumber number, PostingKind kind, (BusinessDate First, BusinessDate Last)? booked = null) =>
        await Lines(number, kind, booked) is { } its ? (its.Debits.Amount, its.Credits.Amount) : null;
}
