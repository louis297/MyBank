using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Migration.Loading;
using MyBank.Migration.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Migration.Tests;

/// <summary>MG5 R18: an answer that stops a load. What was taken on stays, and the batch has not ended.</summary>
public sealed class StoppedLoadTests : LoadFixture
{
    private static readonly PageSizes OfThree = new(3, 3, 5_000);

    private BusinessDateClosing Closing => new(
        LedgerStore.Transactions(Database.Core), new BankCalendar(FirstBusinessDate.Zone, EodStartTime.Midnight), TimeProvider.System, NullLogger<BusinessDateClosing>.Instance);

    [Test]
    public async Task A_customer_number_that_is_used_for_another_customer_stops_the_load_and_the_others_of_the_page_are_taken_on()
    {
        await Make();
        WroteWrongRows = true;
        await Rows(
            "INSERT INTO core.Customer (CustomerNumber, CustomerKind, Name, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
            "VALUES (N'C000002', N'person', N'Another Customer', '2026-12-06', N'local', '2026-12-06T02:00:00+00:00', N'by-hand')");
        Calls? calls = null;

        Assert.That(await Load(around: core => calls = new Calls(core)), Is.EqualTo(1));

        Assert.That(ErrorLines.Where(line => !line.StartsWith("Warning: ", StringComparison.Ordinal)), Is.EqualTo(new[] { "customer C000002: customerNumberUsed" }));
        Assert.That(OutputLines[^1], Is.EqualTo("batch begun"), "the customers were not finished");
        Assert.That(calls!.Asked, Has.Count.EqualTo(2).And.None.StartsWith("accounts"));
        Assert.That(await Rows("SELECT COUNT(*) FROM core.CustomerTakenOn"), Is.EqualTo(new[] { "5" }));
        Assert.That(await Rows("SELECT CONCAT((SELECT COUNT(*) FROM core.BatchBegun), ' ', (SELECT COUNT(*) FROM core.BatchEnded))"), Is.EqualTo(new[] { "1 0" }));
    }

    [Test]
    public async Task A_date_that_was_closed_between_two_runs_leaves_no_way_on()
    {
        await Make();
        await Load(sizes: OfThree, around: core => new Calls(core, after: Kill(2)));
        await Database.MoveTheBusinessDateOn(1);

        Assert.That(await Run("load", Folder), Is.EqualTo(1));

        Assert.That(Error, Does.Contain("notTheDayBefore").And.Contain("2026-12-06").And.Contain("2026-12-07"));
    }

    [Test]
    public async Task A_date_that_is_closed_between_two_pages_stops_the_load()
    {
        await Make();

        Assert.That(await Load(sizes: OfThree, around: core => new Calls(core, before: Do(at: 10, () => Database.MoveTheBusinessDateOn(1)))), Is.EqualTo(1));

        Assert.That(ErrorLines, Has.Length.EqualTo(1).And.All.StartsWith("accounts: notTheDayBefore").And.All.Contains("2026-12-07"));
        Assert.That(await Rows("SELECT COUNT(*) FROM core.Account"), Is.EqualTo(new[] { "3" }), "the page before it stays");
    }

    [Test]
    public async Task A_core_that_stops_taking_business_is_to_be_loaded_again_later()
    {
        await Make();

        Assert.That(await Load(sizes: OfThree, around: core => new Calls(core, before: Do(at: 10, async () => await Closing.Start(CoreToLoad.LoadedOn, CancellationToken.None)))), Is.EqualTo(1));

        Assert.That(ErrorLines, Has.Length.EqualTo(1).And.All.Contains("taking no business").And.All.Contains("a page of accounts").And.All.Contains("run the load again"));
        Assert.That(OutputLines[^1], Is.EqualTo("tax-data 5 0"));
    }

    [Test]
    public async Task While_the_day_as_at_is_closing_a_load_is_refused_and_once_the_next_date_is_open_it_ends()
    {
        await Make(new CoreToLoad { First = BusinessDate.Of(2026, 12, 5) });
        await Closing.Start(BusinessDate.Of(2026, 12, 5), CancellationToken.None);
        Assert.That(await Load(), Is.EqualTo(1));
        Assert.That(ErrorLines, Has.Length.EqualTo(1).And.All.Contains("2026-12-05").And.All.Contains("closing"));

        await Closing.Finish(BusinessDate.Of(2026, 12, 5), CancellationToken.None);

        Assert.That(await Load(), Is.Zero, Error);
        WroteWrongRows = true; // The date was closed by hand, with no run of EOD.
    }

    private static Func<int, Task> Kill(int after) => Do(after, () => throw new KilledException());

    private static Func<int, Task> Do(int at, Func<Task> what) => call => call == at ? what() : Task.CompletedTask;
}
