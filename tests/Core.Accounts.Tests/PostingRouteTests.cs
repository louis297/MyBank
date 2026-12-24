using System.Net;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL7 R21: the operator routes of account postings, in the operator frame. Ana is the operator.</summary>
public sealed class PostingRouteTests : OperatorRouteFixture
{
    private const string Reversals = "/operator/core/reversals";

    [Test]
    public async Task A_posting_is_reversed_once_whether_or_not_it_names_an_account()
    {
        await InFastForward();
        await Start();
        var (cash, account) = (await Cash(), await NewAccount());
        var credit = await Posted(Credit(account, NzdOf(100m), cash));
        var glPosting = await GlPosting(await Cash(), cash, NzdOf(5m));
        Assert.That(await Closing().Close(First, CancellationToken.None), Is.InstanceOf<Core.Ledger.BusinessDates.CloseOutcome.Closed>());

        foreach (var (posting, reference) in new[] { (credit, "OP-undo-1"), (glPosting, "OP-undo-2") })
        {
            var answer = await Program.Post(Reversals, Undo(reference, posting.Id.ToString(), "Booked wrongly"));

            var reversal = (await Postings.Read(PostingReference.Of(reference), CancellationToken.None))!;
            Assert.That((reversal.Reverses, reversal.AskedBy, reversal.Narrative), Is.EqualTo((posting.Id, "ana", Narrative.Of("Booked wrongly"))));
            Assert.That(answer, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"posted","postingId":"{{reversal.Id}}","bookingDate":"2027-03-02","valueDate":"2027-03-01"}""")));
            await Answers(
                Program.Post(Reversals, Undo(reference, posting.Id.ToString())),
                $$"""{"outcome":"alreadyPosted","postingId":"{{reversal.Id}}","bookingDate":"2027-03-02","valueDate":"2027-03-01"}""");

            await Refuses("OP-again", posting.Id.ToString(), $"\"alreadyReversed\",\"reversedByPostingId\":\"{reversal.Id}\"");
            await Refuses("OP-again", reversal.Id.ToString(), "\"isAReversal\"");
            await Refuses(reference, reversal.Id.ToString(), $"\"referenceUsed\",\"postingId\":\"{reversal.Id}\"");
        }

        await Refuses("OP-again", "999999", "\"unknownPosting\"");
        Assert.That(await Postings.Read(PostingReference.Of("OP-again"), CancellationToken.None), Is.Null);

        Task Refuses(string reference, string posting, string reason) =>
            Answers(Program.Post(Reversals, Undo(reference, posting)), $$$"""{"outcome":"refused","reasonKind":"bookkeeping","reason":{{{reason}}}}""");
    }

    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": "017" }""", "reversesPostingId")]
    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": "-1" }""", "reversesPostingId")]
    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": "0" }""", "reversesPostingId")]
    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": 17 }""", "reversesPostingId")]
    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": "99999999999999999999" }""", "reversesPostingId")]
    [TestCase("""{ "postingReference": "1", "reversesPostingId": "17" }""", "postingReference")]
    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": "17", "narrative": "" }""", "narrative")]
    public async Task A_reversal_outside_its_form_answers_400(string body, string named)
    {
        await OnTheSharedDatabase();
        await Start();

        AssertInvalid(await Program.Post(Reversals, body), named);
    }

    [Test]
    public async Task With_no_business_date_each_change_is_to_be_tried_again_later()
    {
        await Empty();
        await Start();

        foreach (var (path, body) in Changes())
        {
            AssertError(await Program.Post(path, body), HttpStatusCode.ServiceUnavailable, "unavailable");
        }
    }

    [Test]
    public async Task With_no_good_credential_each_answers_401_and_writes_nothing()
    {
        await OnTheSharedDatabase();
        await Start();
        WithNoGoodCredential();

        var statuses = new List<HttpStatusCode>();
        foreach (var (path, body) in Changes())
        {
            statuses.Add((await Program.Post(path, body)).Status);
        }

        Assert.That(statuses, Has.Count.EqualTo(1).And.All.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await Postings.Read(PostingReference.Of("OP-good"), CancellationToken.None), Is.Null);
    }

    /// <summary>One good request for each route that changes something.</summary>
    private static (string Path, string Body)[] Changes() => [(Reversals, Undo("OP-good", "17"))];

    private static string Undo(string reference, string posting, string? narrative = null) =>
        $$"""{ "postingReference": "{{reference}}", "reversesPostingId": "{{posting}}"{{(narrative is null ? string.Empty : $", \"narrative\": \"{narrative}\"")}} }""";
}
