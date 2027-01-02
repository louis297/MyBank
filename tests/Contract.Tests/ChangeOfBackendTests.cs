using System.Diagnostics;
using System.Net;
using System.Text.Json;
using static MyBank.Contract.Tests.EndOfDayStatementTests;
using static MyBank.Contract.Tests.PaymentInstructionTests;
using static MyBank.Contract.Tests.PaymentInstructionWithoutThemTests;
using static MyBank.Contract.Tests.ReturnInstructionTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CO2 R19 and R31: a bank whose backend is changed, as a consumer sees it. It holds what it pulled before the change, and goes on with it afterwards. Each test has
/// a bank under test of its own, which goes on with a second backend on the same database.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.Changes))]
public sealed class ChangeOfBackendTests(string from, string to)
{
    [Test]
    public async Task What_a_consumer_holds_goes_on_as_one_unbroken_feed_and_business_in_flight_is_finished()
    {
        await using var bank = await BankUnderTest.Start(from);
        var held = await Before(bank);
        await NotReady(bank, held);
        var (nzd, usd) = await Between(bank, held);
        await CarriedOver(bank);
        await OneUnbrokenFeed(bank, held, nzd, usd);
        await InFlight(bank, held, nzd);
        await TheNewCoreGoesOn(bank, held);
    }

    [Test]
    public async Task A_difference_in_one_account_refuses_the_carry_over_of_every_feed()
    {
        await using var bank = await BankUnderTest.Start(from);
        var (agrees, _) = await Funded(bank);
        var (differs, _) = await Funded(bank);
        await CheckOnceItIs("ready", bank);

        await bank.GoOnWith(to, [await AccountThatGoesOn.Of(agrees), await AccountThatGoesOn.Of(differs) with { Balance = 1000.01m }]);
        var before = await bank.ReadFeeds();
        var refused = await bank.CarryOver(from, to);

        Assert.That(ResultOf(refused), Is.EqualTo("refused"), refused.ToString());
        Assert.That(ReasonsOf(refused), Is.Empty);
        Assert.That(
            refused.GetProperty("feeds").EnumerateArray().ToDictionary(feed => feed.GetProperty("accountNumber").GetString()!, ReasonsOf),
            Is.EqualTo(new Dictionary<string, string[]> { [agrees.Number] = [], [differs.Number] = ["balanceDiffers"] }));
        Assert.That((await bank.ReadFeeds()).Select(AsText), Is.EqualTo(before.Select(AsText)), "a feed has changed");
        Assert.That(before.Values.Select(feed => feed.GetProperty("backend").GetString()), Has.All.EqualTo(from));
    }

    [Test]
    public async Task A_feed_that_differs_at_its_first_check_gives_what_it_gave_and_then_the_error_until_it_is_put_right()
    {
        await using var bank = await BankUnderTest.Start(from);
        var (agrees, ofAgrees) = await Funded(bank);
        var (differs, ofDiffers) = await Funded(bank);
        await CheckOnceItIs("ready", bank);
        var there = await bank.GoOnWith(to, [await AccountThatGoesOn.Of(agrees), await AccountThatGoesOn.Of(differs)]);

        await bank.StopWorker();
        Assert.That(ResultOf(await bank.CarryOver(from, to)), Is.EqualTo("carriedOver"));
        await there[1].DifferBy(0.01m);
        await there[0].Credit(40m);
        await there[1].Credit(40m);
        await bank.StartWorker();

        await ofDiffers.PullUntil(got => got.Kind == "feedStopped");
        for (var n = 0; n < 3; n++)
        {
            Assert.That((await ofDiffers.Pull()).Kind, Is.EqualTo("feedStopped"), "never an empty page");
        }

        Assert.That(ofDiffers.Entries, Has.Count.EqualTo(1), "no entry came before the feed stopped");
        var fromTheStart = (await ofDiffers.AskAgainFromTheStart()).Page!;
        Assert.That((fromTheStart.Entries.Count, fromTheStart.HasMore), Is.EqualTo((1, false)));
        await ofAgrees.PullUntil(_ => ofAgrees.Entries.Count == 2);

        await there[1].PutRight();
        await ofDiffers.PullUntil(_ => ofDiffers.Entries.Count == 2);
        Assert.That((ofDiffers.Entries[1].Amount, ofDiffers.LastPage!.Balance), Is.EqualTo(("40.00", "1040.00")));
    }

    /// <summary>
    /// Part 1: two feeds, a payment that was sent and came back, one that was sent, an inward payment, the statements of a date that ended, an accepted payment that no
    /// window has taken, and an instruction whose answer the consumer dropped.
    /// </summary>
    private static async Task<Held> Before(BankUnderTest bank)
    {
        var (nzd, usd) = (await bank.ServedAccount(), await bank.ServedAccount("USD"));
        await nzd.Credit(1000m);
        await usd.Credit(500m);
        var line = new LineThatDropsAnAnswer(bank);
        var ofNzd = bank.Consumer(nzd.Number, through: line.Send);
        var ofUsd = bank.Consumer(usd.Number);
        await ofNzd.PullUntil(_ => ofNzd.Entries.Count == 1);
        await ofUsd.PullUntil(_ => ofUsd.Entries.Count == 1);

        var cameBack = Instruction("50.00");
        var sent = Instruction("100.00");
        var paymentThatCameBack = (await Accepted(ofNzd, cameBack)).PaymentId;
        var paymentThatWasSent = (await Accepted(ofNzd, sent)).PaymentId;
        await bank.SettleAWindow();
        await ofNzd.PullUntil(_ => ofNzd.AcceptedWithNoEntry.Count == 0);
        Assert.That(await bank.ComesBack(paymentThatCameBack), Is.EqualTo("recorded"));
        await bank.SettleAWindow();
        await ofNzd.PullUntil(_ => ofNzd.CameBack.ContainsKey(cameBack.InstructionId));
        var (inward, _) = await Arrived(bank, nzd, ofNzd);

        var ended = await EndTheDate(bank);
        var statements = new List<(ReferenceConsumer Consumer, string Date, Stated Before)>();
        foreach (var consumer in new[] { ofNzd, ofUsd })
        {
            await StatementOf(consumer, ended);
            statements.Add((consumer, ended, await consumer.AskStatement(ended)));
        }

        var accepted = Instruction("200.00");
        await Accepted(ofNzd, accepted);
        var dropped = Instruction("10.00");
        line.DropTheNextAnswer();
        Assert.That((await ofNzd.Send(dropped)).Status, Is.Null);
        await ofNzd.PullUntil(_ => ofNzd.Entries.Any(entry => entry.EndToEndId == dropped.InstructionId) && ofNzd.AcceptedWithNoEntry.Count == 0);
        Assert.That(ofNzd.AnswerTo(dropped.InstructionId), Is.Null);
        return new Held(nzd, usd, ofNzd, ofUsd, sent, paymentThatWasSent, inward, accepted, dropped, line.Dropped!, statements);
    }

    /// <summary>Part 2: an instruction that the backend has not booked stands in the way, and its completion and the end of the date clear it.</summary>
    private async Task NotReady(BankUnderTest bank, Held held)
    {
        await CheckOnceItIs("ready", bank);
        var instruction = Instruction("20.00");
        await bank.Backend.StopTakingBookings();
        AssertUnavailable(await held.OfNzd.Send(instruction));

        var check = await bank.CheckCarryOver(from, to);
        Assert.That(ResultOf(check), Is.EqualTo("notReady"), check.ToString());
        Assert.That(ReasonsOf(check), Is.EqualTo(new[] { "waitingWork" }), check.ToString());
        Assert.That(check.GetProperty("waitingWork").GetProperty("instructions").GetInt32(), Is.EqualTo(1));

        await bank.Backend.TakeBookingsAgain();
        Assert.That((await held.OfNzd.SendUntilAnswered(instruction)).Answer?.Answer, Is.EqualTo("accepted"));
        await held.OfNzd.PullUntil(_ => held.OfNzd.AcceptedWithNoEntry.Count == 0);
        var ended = await EndTheDate(bank);
        foreach (var consumer in new[] { held.OfNzd, held.OfUsd })
        {
            await StatementOf(consumer, ended);
            held.Statements.Add((consumer, ended, await consumer.AskStatement(ended)));
        }

        var ready = await CheckOnceItIs("ready", bank);
        Assert.That(ready.GetProperty("arrivingSideChecked").GetBoolean(), Is.False);
        Assert.That(ready.GetProperty("acceptedBusinessDate").GetString(), Is.EqualTo(Text(await bank.Backend.BusinessDate())));
    }

    /// <summary>Part 3: the hosts are on the second backend, and the feeds are not. Nothing new comes, nothing is lost, and no instruction is taken.</summary>
    private async Task<(ITestAccount Nzd, ITestAccount Usd)> Between(BankUnderTest bank, Held held)
    {
        var there = await bank.GoOnWith(to, [await AccountThatGoesOn.Of(held.Nzd), await AccountThatGoesOn.Of(held.Usd)]);
        foreach (var host in new[] { bank.Api, bank.Worker })
        {
            await BankUnderTest.WaitForHealth(host, "channels:feeds", "degraded");
        }

        foreach (var consumer in new[] { held.OfNzd, held.OfUsd })
        {
            var cursor = consumer.Cursor;
            var page = (await consumer.Pull()).Page!;
            Assert.That((page.Entries.Count, page.Cursor, page.HasMore), Is.EqualTo((0, cursor, false)));
        }

        // It is sent with no consumer that holds it: the bank is to have no record of it.
        var refused = await bank.Consumer(held.Nzd.Number, ids: new RunIds()).Send(Instruction("30.00"));
        AssertUnavailable(refused);
        Assert.That(await bank.ReadWaitingWork(), Is.EqualTo((0, 0, 0)));
        Assert.That(await there[0].MovementsAskedFor(), Is.Zero);
        return (there[0], there[1]);
    }

    /// <summary>Part 5: the operator carries the feeds over, and a repeat is harmless.</summary>
    private async Task CarriedOver(BankUnderTest bank)
    {
        var check = await bank.CheckCarryOver(from, to);
        Assert.That((ResultOf(check), check.GetProperty("arrivingSideChecked").GetBoolean()), Is.EqualTo(("ready", true)), check.ToString());

        var carried = await bank.CarryOver(from, to);
        var again = await bank.CarryOver(from, to);

        Assert.That((ResultOf(carried), ResultOf(again)), Is.EqualTo(("carriedOver", "alreadyCarriedOver")), $"{carried}\n{again}");
        Assert.That((await bank.ReadFeeds()).Values.Select(feed => feed.GetProperty("backend").GetString()), Is.EqualTo(new[] { to, to }));
        foreach (var host in new[] { bank.Api, bank.Worker })
        {
            await BankUnderTest.WaitForHealth(host, "channels:feeds", "healthy");
        }
    }

    /// <summary>Part 6: the next page goes on from the cursor, a second consumer gets from the start what the first holds, and a statement from before is what it was.</summary>
    private static async Task OneUnbrokenFeed(BankUnderTest bank, Held held, ITestAccount nzd, ITestAccount usd)
    {
        foreach (var (consumer, account) in new[] { (held.OfNzd, nzd), (held.OfUsd, usd) })
        {
            var before = consumer.Entries.Count;
            var balance = ConsumerPage.Number(consumer.LastPage!.Balance);
            await account.Credit(40m);
            await consumer.PullUntil(_ => consumer.Entries.Count > before);
            Assert.That((consumer.Entries.Count, consumer.Entries[^1].Amount, ConsumerPage.Number(consumer.LastPage!.Balance)), Is.EqualTo((before + 1, "40.00", balance + 40m)));
            await consumer.AskAgainForAll();

            var second = bank.Consumer(account.Number, ids: new RunIds(), onlyReads: true);
            await second.PullUntil(_ => second.Entries.Count == consumer.Entries.Count);
            Assert.That(second.Entries, Is.EqualTo(consumer.Entries));
        }

        foreach (var (consumer, date, before) in held.Statements)
        {
            await AssertTheSameBytes(consumer, date, before);
        }
    }

    /// <summary>Part 7: what was open when the backend changed is finished, and only what moves money is booked in the second backend.</summary>
    private static async Task InFlight(BankUnderTest bank, Held held, ITestAccount nzd)
    {
        var consumer = held.OfNzd;
        var sentAgain = await consumer.Send(held.Dropped);
        Assert.That(sentAgain.Text, Is.EqualTo(held.DroppedAnswer));
        Assert.That(await nzd.MovementsAskedFor(), Is.Zero, "an instruction that was answered is not booked again");

        // The accepted payment, the one whose answer was dropped and the one that had to wait: a window sends them, and books nothing.
        var window = await bank.WindowOnceItIs("settled", await bank.AskForWindow());
        Assert.That((window.GetProperty("paymentsSent").GetInt32(), window.GetProperty("bookings").GetInt32()), Is.EqualTo((3, 0)), window.ToString());
        Assert.That(await bank.ComesBack(consumer.AnswerTo(held.Accepted.InstructionId)!.PaymentId, "AC06"), Is.EqualTo("recorded"), "it was sent");
        Assert.That(await nzd.MovementsAskedFor(), Is.Zero);

        Assert.That(await bank.ComesBack(held.PaymentThatWasSent), Is.EqualTo("recorded"));
        await bank.SettleAWindow();
        await consumer.PullUntil(_ => consumer.CameBack.ContainsKey(held.Sent.InstructionId) && consumer.CameBack.ContainsKey(held.Accepted.InstructionId));
        foreach (var (instruction, amount) in new[] { (held.Sent, "100.00"), (held.Accepted, "200.00") })
        {
            var debit = consumer.Entries.Single(entry => entry.Direction == "DBIT" && entry.EndToEndId == instruction.InstructionId);
            var credit = consumer.Entries.Single(entry => entry.Direction == "CRDT" && entry.EndToEndId == instruction.InstructionId);
            Assert.That((credit.ReturnOf, credit.Amount), Is.EqualTo((debit.EntryId, amount)));
        }

        Assert.That(await nzd.MovementsAskedFor(), Is.EqualTo(2));

        var back = Return(held.Inward);
        await Accepted(consumer, back);
        await consumer.PullUntil(_ => consumer.AcceptedWithNoEntry.Count == 0);
        AssertWentBack(consumer.Entries[^1], held.Inward, "MS02", back.InstructionId);
        Assert.That(await nzd.MovementsAskedFor(), Is.EqualTo(3));
        Assert.That(await nzd.Balance(), Is.EqualTo(ConsumerPage.Number(consumer.LastPage!.Balance)));
    }

    /// <summary>Part 8: the second backend ends its first date, and the statement of it goes on from the last one before the change.</summary>
    private static async Task TheNewCoreGoesOn(BankUnderTest bank, Held held)
    {
        var ended = await EndTheDate(bank);
        foreach (var consumer in new[] { held.OfNzd, held.OfUsd })
        {
            var last = held.Statements.Last(its => its.Consumer == consumer).Before.Statement!;
            var next = await StatementOf(consumer, ended);
            Assert.That((next.Opening.Signed, next.Opening.Currency), Is.EqualTo((last.Closing.Signed, last.Closing.Currency)));
            Assert.That(next.Closing.Signed, Is.EqualTo(ConsumerPage.Number(consumer.LastPage!.Balance)));
        }
    }

    private async Task<JsonElement> CheckOnceItIs(string result, BankUnderTest bank)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var check = await bank.CheckCarryOver(from, to);
            if (ResultOf(check) == result)
            {
                return check;
            }

            if (clock.Elapsed >= Waiting.Limit)
            {
                throw new TimeoutException($"The check is not {result} after {Waiting.Limit.TotalSeconds} seconds: {check}\n{bank.Worker.Output}");
            }

            await Task.Delay(200);
        }
    }

    private static string ResultOf(JsonElement answer) => answer.GetProperty("result").GetString()!;

    private static string[] ReasonsOf(JsonElement of) => [.. of.GetProperty("reasons").EnumerateArray().Select(reason => reason.GetString()!)];

    private static string AsText(KeyValuePair<string, JsonElement> feed) => feed.Value.GetRawText();

    /// <summary>What the consumers hold when the backend changes, and what is open.</summary>
    private sealed record Held(
        ITestAccount Nzd,
        ITestAccount Usd,
        ReferenceConsumer OfNzd,
        ReferenceConsumer OfUsd,
        ConsumerInstruction Sent,
        string PaymentThatWasSent,
        ConsumerEntry Inward,
        ConsumerInstruction Accepted,
        ConsumerInstruction Dropped,
        string DroppedAnswer,
        List<(ReferenceConsumer Consumer, string Date, Stated Before)> Statements);

    /// <summary>The way from a consumer to the bank, which drops an answer when a test says so: the bank has it, and the consumer does not.</summary>
    private sealed class LineThatDropsAnAnswer(BankUnderTest bank)
    {
        private bool _drops;

        /// <summary>The answer that was dropped.</summary>
        public string? Dropped { get; private set; }

        public void DropTheNextAnswer() => _drops = true;

        public async Task<HttpResponseMessage> Send(HttpRequestMessage request)
        {
            var response = await bank.Send(request);
            if (!_drops)
            {
                return response;
            }

            _drops = false;
            using (response)
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Dropped = await response.Content.ReadAsStringAsync();
            }

            throw new HttpRequestException("The test dropped the answer.");
        }
    }
}
