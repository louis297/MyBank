using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R21: reading a posting.</summary>
public sealed class PostingReadingTests : PostingFixture
{
    [Test]
    public async Task A_posting_is_read_by_its_id_and_by_its_reference()
    {
        await OnTheSharedDatabase();
        PostingLine[] lines = [Debit(await Cash(), 100m), Credit(await Capital(), 60m), Credit(await Capital(), 40m)];
        var asked = Asked(lines) with { Narrative = Narrative.Of("Capital paid in") };
        var posted = await Posted(asked);

        var byId = await Postings.Read(posted.PostingId, CancellationToken.None);
        var byReference = await Postings.Read(asked.Reference, CancellationToken.None);

        Assert.That(byId?.Lines, Is.EqualTo(lines));
        Assert.That(byReference?.Lines, Is.EqualTo(lines));
        Assert.That(byId! with { Lines = lines }, Is.EqualTo(byReference! with { Lines = lines }));
        Assert.That(byId! with { Lines = lines }, Is.EqualTo(new Posting(
            posted.PostingId, asked.Reference, PostingKind.Movement, Today, Today, Afternoon, "local", Narrative.Of("Capital paid in"), null, null, lines)));
    }

    [Test]
    public async Task A_posting_with_no_narrative_is_read_with_none()
    {
        await OnTheSharedDatabase();
        var asked = Asked(Debit(await Cash(), 1m), Credit(await Capital(), 1m));
        await Posted(asked);

        Assert.That((await Postings.Read(asked.Reference, CancellationToken.None))!.Narrative, Is.Null);
    }

    [Test]
    public async Task A_line_that_names_an_account_is_read_with_the_account_and_its_line_number()
    {
        await InFastForwardWithMadeUpAccounts();
        PostingLine[] lines = [Debit(await Cash(), 100m), CreditOf(await Deposits(), 100m, 7001, 1)];
        var posted = await Posted(Asked(lines));

        Assert.That((await Postings.Read(posted.PostingId, CancellationToken.None))!.Lines, Is.EqualTo(lines));
    }

    [Test]
    public async Task An_id_and_a_reference_that_no_posting_has_are_unknown()
    {
        await OnTheSharedDatabase();

        Assert.That(await Postings.Read(PostingId.Of(long.MaxValue), CancellationToken.None), Is.Null);
        Assert.That(await Postings.Read(LedgerFixtures.PostingReference(), CancellationToken.None), Is.Null);
    }
}
