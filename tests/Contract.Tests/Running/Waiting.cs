using System.Diagnostics;
using System.Net;

namespace MyBank.Contract.Tests;

/// <summary>Waiting like a client (CH3 R32): a test does not know when intake has run, so it pulls until what it waits for is there.</summary>
public static class Waiting
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Pulls, with a short pause between two pulls, until the test finds what it waits for, and gives back what the last
    /// pull got. Throws a <see cref="TimeoutException"/> with what it last got when the time is over.
    /// </summary>
    public static async Task<Pulled> PullUntil(this ReferenceConsumer consumer, Func<Pulled, bool> there, int? limit = null, TimeSpan? within = null)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var pulled = await consumer.Pull(limit);
            if (there(pulled))
            {
                return pulled;
            }

            if (clock.Elapsed >= (within ?? Limit))
            {
                throw new TimeoutException($"{consumer.Account}: what the test waits for did not come in {(within ?? Limit).TotalSeconds} seconds. The last pull got {pulled}");
            }

            await Task.Delay(Pause);
        }
    }

    /// <summary>
    /// Asks for the statement of a date, with a short pause between two requests, until the test finds what it waits for, and
    /// gives back what the last request got (CH8 R34).
    /// </summary>
    public static async Task<Stated> AskStatementUntil(this ReferenceConsumer consumer, string date, Func<Stated, bool> there)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var stated = await consumer.AskStatement(date);
            if (there(stated))
            {
                return stated;
            }

            if (clock.Elapsed >= Limit)
            {
                throw new TimeoutException($"{consumer.Account}: what the test waits for did not come for {date} in {Limit.TotalSeconds} seconds. The last request got {stated}");
            }

            await Task.Delay(Pause);
        }
    }

    /// <summary>The statement of a date that has ended, once it is there. An error of the client's own ends the wait: no waiting changes it.</summary>
    public static async Task<Stated> StatementOnceThere(this ReferenceConsumer consumer, string date)
    {
        var stated = await consumer.AskStatementUntil(date, got => got.Statement is not null || got.Status is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError);
        Assert.That(stated.Statement, Is.Not.Null, $"{consumer.Account}, {date}: {stated}");
        return stated;
    }

    /// <summary>
    /// Sends an instruction again, with a short pause, for as long as the bank answers unavailable: another may be at work
    /// on it (CH4 R20). Gives back what the last sending got.
    /// </summary>
    public static async Task<Sent> SendUntilAnswered(this ReferenceConsumer consumer, ConsumerSending instruction)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var sent = await consumer.Send(instruction);
            if (sent.Kind != "unavailable" || clock.Elapsed >= Limit)
            {
                return sent;
            }

            await Task.Delay(Pause);
        }
    }
}
