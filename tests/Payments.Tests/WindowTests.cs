using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Payments.Clearing;
using MyBank.Payments.Store;
using MyBank.Payments.Tests.Support;

namespace MyBank.Payments.Tests;

/// <summary>CH5 R11 and R21: asking for a settlement window, and reading one, each test on a fresh database.</summary>
public sealed class WindowTests : ClearingFixture
{
    protected override bool OnAFreshDatabase => true;

    [Test]
    public async Task A_first_request_records_a_window_and_the_same_again_is_given_its_number()
    {
        var request = NewRequest();

        var outcome = await AskForWindow(request);
        Time.Advance(TimeSpan.FromSeconds(5));
        var again = await AskForWindow(request);

        var window = (await Windows()).Single();
        Assert.That(
            (window.RequestId, window.RequestedBy, window.RequestedAt, window.State, window.CutOffAt, window.SettledAt),
            Is.EqualTo((request.Text, Operator, Now, "requested", (DateTimeOffset?)null, (DateTimeOffset?)null)));
        Assert.That((outcome, again), Is.EqualTo((new RequestWindowOutcome.Recorded(window.WindowNumber), new RequestWindowOutcome.Recorded(window.WindowNumber))));
        Assert.That(
            Log.Entries.Where(entry => entry.Level == LogLevel.Information).Select(entry => entry.Message),
            Is.EqualTo(new[] { $"Recorded the settlement window {window.WindowNumber}, asked for by {Operator}." }));
    }

    [Test]
    public async Task Another_request_id_records_a_second_window_with_a_higher_number()
    {
        var first = await AskForWindow();
        var second = await AskForWindow();

        Assert.That(second, Is.GreaterThan(first));
        Assert.That((await Windows()).Select(row => row.WindowNumber), Is.EqualTo(new[] { first, second }));
    }

    [Test]
    public async Task Of_twenty_at_once_one_records_the_window_and_every_one_is_given_its_number()
    {
        var request = NewRequest();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => AskForWindow(request))));

        Assert.That(outcomes, Is.All.EqualTo(new RequestWindowOutcome.Recorded((await Windows()).Single().WindowNumber)));
    }

    [Test]
    public async Task A_window_that_is_not_carried_out_yet_is_read_with_nothing_in_its_batch()
    {
        await Inject(NewRequest(), Inward());
        var number = await AskForWindow();

        Assert.That(await Read(number), Is.EqualTo(new WindowReport(number, "requested", Operator, Now, null, null, 0, 0, 0, 0)));
        Assert.That(await Read(int.MaxValue), Is.Null);
    }

    [Test]
    public async Task The_read_waits_for_nobody_who_is_at_work_on_the_window()
    {
        var number = await AskForWindow();
        await using var connection = new SqlConnection(Store);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var update = new SqlCommand("UPDATE payments.SettlementWindow SET State = State WHERE WindowNumber = @number", connection, transaction);
        update.Parameters.AddWithValue("@number", number);
        Assert.That(await update.ExecuteNonQueryAsync(), Is.EqualTo(1));

        Assert.That((await Read(number).WaitAsync(TimeSpan.FromSeconds(3)))?.State, Is.EqualTo("requested"));
    }

    private async Task<List<SettlementWindowRecord>> Windows()
    {
        await using var context = Contexts.Create();
        return await context.Windows.AsNoTracking().OrderBy(row => row.WindowNumber).ToListAsync();
    }
}
