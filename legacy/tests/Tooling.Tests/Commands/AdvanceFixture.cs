using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// What the tests of <c>open</c>, <c>advance</c> and <c>rebuild</c> share (LG4, "Test list"): those of <c>book</c>,
/// and after each test the check of R13: every <c>POST /businessdate</c> names the type <c>BUSINESS_DATE</c>, and was
/// sent on a Fineract with no business date, for the first business date, or for the day after the business date
/// Fineract had.
/// </summary>
public abstract class AdvanceFixture : BookFixture
{
    /// <summary>The reads of LG4 R4, in their order, when Fineract has no business date.</summary>
    public static readonly string[] OpenReads =
        ["GET /configurations/name/enable-business-date", "GET /businessdate", "GET /jobs", "GET /clients?limit=1"];

    /// <summary>The reads of LG4 R8, in their order.</summary>
    public static readonly string[] AdvanceReads = ["GET /businessdate", "GET /jobs"];

    public const string StartJob = "POST /jobs/short-name/ACC_RBAL?command=executeJob";
    public const string ReadJob = "GET /jobs/short-name/ACC_RBAL";
    public const string Move = "POST /businessdate";

    [TearDown]
    public void TheDateMovesOnlyAsR13Says()
    {
        foreach (var write in Bank.DateWrites)
        {
            Assert.That(write.Type, Is.EqualTo("BUSINESS_DATE"), write.ToString());
            Assert.That(write.Asked, Is.EqualTo(write.Held is { } held ? held.AddDays(1) : FirstOfTheBank), write.ToString());
        }
    }

    /// <summary>The first business date of the bank the test tells the command.</summary>
    protected DateOnly FirstOfTheBank { get; set; } = First;

    protected Task<int> Open(params string[] words) => Run(["open", .. words]);

    /// <summary>Runs <c>advance</c>, and moves the test's time on, half a second at a time, while it waits.</summary>
    protected async Task<int> Advance(params string[] arguments)
    {
        var run = Run(["advance", .. arguments]);
        await Time.RunUntil(run, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(300));
        return await run;
    }

    /// <summary>The jobs that are on, in the order of Fineract's list.</summary>
    protected IReadOnlyList<FakeBank.Job> JobsOn => [.. Bank.Jobs.Where(job => job.Active)];

    /// <summary>The body of a <c>POST /businessdate</c> for a date, as the spec gives it.</summary>
    public static JsonNode DateBody(DateOnly date) => JsonNode.Parse(
        $$"""{"type":"BUSINESS_DATE","date":"{{Text(date)}}","dateFormat":"yyyy-MM-dd","locale":"en"}""")!;
}
