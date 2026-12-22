using MyBank.Backends.Port.Domain;
using MyBank.FineractStandIn;

namespace MyBank.Backends.Fineract.Tests.Support;

/// <summary>A stand-in with one account, and the adapter in front of it.</summary>
internal sealed record Bank(StandIn StandIn, StandInAccount Account, FineractBackend Backend)
{
    public static bool IsAccount(StandInRequest request) => request.Path.Split('/') is ["", "savingsaccounts", "external-id", _];

    public static bool IsProduct(StandInRequest request) => request.Path.StartsWith("/savingsproducts/", StringComparison.Ordinal);

    public static bool IsJournal(StandInRequest request) => request.Path == "/journalentries" && request.Parameter("transactionDetails") == "true";

    /// <summary>The second look at the end of the journal (CH9 R23), which asks for no details.</summary>
    public static bool IsLook(StandInRequest request) => request.Path == "/journalentries" && request.Parameter("transactionDetails") is null;

    /// <summary>One of the two writes of a booking (CH4 R38).</summary>
    public static bool IsWrite(StandInRequest request) => request.Method == "POST";

    /// <summary>The read of one transaction by its id, for its booking reference (CH4 R40).</summary>
    public static bool IsTransaction(StandInRequest request) => request.Method == "GET" && IsTransactionPath(request.Path.Split('/'));

    private static bool IsTransactionPath(string[] parts) => parts is ["", "savingsaccounts", _, "transactions", _];

    /// <summary>The look for a booking reference (CH4 R36).</summary>
    public static bool IsBookingLook(StandInRequest request) => request.Path.Contains("/transactions/external-id/", StringComparison.Ordinal);

    public Task<ActivityAnswer> Ask(IntakePosition? after = null, StandInAccount? account = null) =>
        Backend.ActivityAfter(AccountNumber.Of((account ?? Account).AccountNumber), after, CancellationToken.None);

    /// <summary>
    /// The page after a position. It is asked for twice, and both are the same page (CH2 R26), when nothing is written
    /// in between.
    /// </summary>
    public async Task<ActivityPage> Page(IntakePosition? after = null, StandInAccount? account = null)
    {
        var page = await OnePage(after, account);
        AssertSame(await OnePage(after, account), page);
        return page;
    }

    /// <summary>The page after a position, asked for once.</summary>
    public async Task<ActivityPage> OnePage(IntakePosition? after = null, StandInAccount? account = null)
    {
        var answer = await Ask(after, account);
        Assert.That(answer, Is.TypeOf<ActivityAnswer.Found>(), (answer as ActivityAnswer.Unreachable)?.Reason);
        var page = ((ActivityAnswer.Found)answer).Page;
        AssertUndoingsComeAfter(page);
        return page;
    }

    public async Task<string> Unreachable(IntakePosition? after = null)
    {
        var answer = await Ask(after);
        Assert.That(answer, Is.TypeOf<ActivityAnswer.Unreachable>());
        var reason = ((ActivityAnswer.Unreachable)answer).Reason;
        AdapterFixture.AssertClean(reason);
        return reason;
    }

    public static void AssertSame(ActivityPage again, ActivityPage page)
    {
        Assert.That(again.Items, Is.EqualTo(page.Items), "the same items again");
        Assert.That((again.Position, again.IsLast, again.Balance), Is.EqualTo((page.Position, page.IsLast, page.Balance)), "the same page again");
    }

    /// <summary>The source ids of a page's items, in their order.</summary>
    public static IEnumerable<string?> Ids(ActivityPage page) => page.Items.Select(item => item.Source?.Id);

    /// <summary>An undoing whose movement is in the page too comes after it (CH2 R26).</summary>
    private static void AssertUndoingsComeAfter(ActivityPage page)
    {
        var sources = page.Items.Select(item => item.Source).ToList();
        for (var at = 0; at < page.Items.Count; at++)
        {
            if (page.Items[at] is Undoing undoing && sources.IndexOf(undoing.Undoes) is >= 0 and var movement)
            {
                Assert.That(movement, Is.LessThan(at), $"{undoing.Source} comes after {undoing.Undoes}");
            }
        }
    }
}
