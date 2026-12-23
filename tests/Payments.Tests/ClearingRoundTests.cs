using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Tests.Support;
using MyBank.Platform;

namespace MyBank.Payments.Tests;

/// <summary>
/// CH11 R9: clearing goes on at each tick where the one before it ended, and round again, in a small host of the test's, each on a
/// fresh database. The order of the credits is by window, and then by booking reference, by which this names them.
/// </summary>
public sealed class ClearingRoundTests : ClearingFixture
{
    private static readonly BookingAnswer OutOfReach = new BookingAnswer.TryAgainLater("the canned backend is out of reach");

    /// <summary>How many credits the test has looked at.</summary>
    private int _seen;

    protected override bool OnAFreshDatabase => true;

    [Test]
    public async Task A_hundred_credits_that_are_never_booked_keep_no_later_window_from_being_settled()
    {
        await Injected(100);
        var first = await AskForWindow();
        Backend.Answer = OutOfReach;
        var host = await StartClearing();
        var never = await InOrder();
        Assert.That(Asked(), Is.EqualTo(never));

        await Injected(20);
        var second = await AskForWindow();
        Backend.AnswerTo = asked => never.Contains(asked.Reference.Text) ? OutOfReach : new BookingAnswer.Booked();
        await Tick(host);

        var asked = Asked();
        Assert.That(asked, Has.Count.EqualTo(100));
        Assert.That(asked.Take(20), Is.EquivalentTo(await InOrder("booked")), "the 20 of the second window come first");
        Assert.That(asked.Skip(20), Is.EqualTo(never[..80]), "and then round again");
        Assert.That(((await Read(first))!.State, (await Read(second))!.State), Is.EqualTo(("settling", "settled")));
        Assert.That(await InOrder(), Is.EqualTo(never));
    }

    [Test]
    public async Task Each_tick_takes_the_hundred_after_the_last_across_windows_and_goes_on_from_the_start()
    {
        await InThreeWindows();
        Backend.Answer = OutOfReach;
        var all = await InOrder();
        Assert.That(all, Has.Count.EqualTo(250));

        var host = await StartClearing();
        Assert.That(Asked(), Is.EqualTo(all[..100]));
        await Tick(host);
        Assert.That(Asked(), Is.EqualTo(all[100..200]));
        await Tick(host);
        Assert.That(Asked(), Is.EqualTo(all[200..].Concat(all[..50])));
        await Tick(host);
        Assert.That(Asked(), Is.EqualTo(all[50..150]));
        Assert.That(await InOrder(), Is.EqualTo(all), "nothing is given up");
    }

    [Test]
    public async Task A_tick_that_does_not_get_the_clearing_lock_leaves_the_place()
    {
        await Injected(150);
        await AskForWindow();
        Backend.Answer = OutOfReach;
        var host = await StartClearing();
        var all = await InOrder();
        Assert.That(Asked(), Is.EqualTo(all[..100]));

        await using (var connection = new SqlConnection(Store))
        {
            await connection.OpenAsync();
            await using var held = await SessionLock.TryTake(connection, ClearingTick.LockName, CancellationToken.None);
            Assert.That(held, Is.Not.Null);
            await Tick(host);
            Assert.That(Asked(), Is.Empty);
        }

        await Tick(host);
        Assert.That(Asked(), Is.EqualTo(all[100..].Concat(all[..50])));
    }

    /// <summary>Injects so many inward payments, whose credits wait for a window.</summary>
    private async Task Injected(int count)
    {
        for (var n = 0; n < count; n++)
        {
            await Inject(NewRequest(), Inward());
        }
    }

    /// <summary>Has 80, 90 and 80 credits cut off in three windows, by a worker whose backend books none.</summary>
    private async Task InThreeWindows()
    {
        var before = OneTick(new CannedBookingBackend { Answer = OutOfReach });
        foreach (var count in new[] { 80, 90, 80 })
        {
            await Injected(count);
            await AskForWindow();
            await before.Run(CancellationToken.None);
        }
    }

    /// <summary>The booking references of the credits in a state, in the order of clearing.</summary>
    private async Task<List<string>> InOrder(string state = "settling")
    {
        await using var context = Contexts.Create();
        var rows = await context.ClearingBookings.AsNoTracking().Where(row => row.State == state).ToListAsync();
        return [.. rows.OrderBy(row => row.WindowNumber).ThenBy(row => row.BookingReference, StringComparer.Ordinal).Select(row => row.BookingReference)];
    }

    /// <summary>The credits that the backend was asked for since the test last looked, in order.</summary>
    private List<string> Asked()
    {
        var asked = CreditsAsked.Skip(_seen).Select(credit => credit.Reference.Text).ToList();
        _seen += asked.Count;
        return asked;
    }
}
