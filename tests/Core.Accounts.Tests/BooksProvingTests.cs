using System.Reflection;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL6 R9 to R13: proving the books, and the last proof run.</summary>
public sealed class BooksProvingTests : ProofFixture
{
    /// <summary>A core in fast-forward where 1,000.00 is paid in and an account is credited with 300.00.</summary>
    private async Task<AccountNumber> Books()
    {
        await ACore();
        await PaidIn();
        return await AccountWith(300m);
    }

    private static (int, int, int) CountsOf(ProofRun run) => (run.Found.UnbalancedCurrencies, run.Found.DifferingGlAccounts, run.Found.DifferingAccounts);

    [Test]
    public void A_proof_run_id_is_a_whole_number_from_1_and_is_written_as_digits()
    {
        Assert.That((ProofRunId.Of(1).Value, ProofRunId.Of(17).ToString(), ProofRunId.Of(long.MaxValue).ToString()), Is.EqualTo((1L, "17", "9223372036854775807")));
        Assert.That(() => ProofRunId.Of(0), Throws.InstanceOf<ArgumentOutOfRangeException>());
        Assert.That(() => ProofRunId.Of(-1), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public async Task Books_that_agree_are_recorded_as_proved()
    {
        await Books();
        var request = NewRequest();

        var run = await Recorded(Prove(request));

        Assert.That((run.RunOn, run.RunBy, run.RunAt, run.Found.Books, CountsOf(run)), Is.EqualTo((First, "local", Afternoon, ProvedBooks.Agree, (0, 0, 0))));
        var row = (await ProofRuns()).Single();
        Assert.That(row.ProofRun(), Is.EqualTo(run));
        Assert.That((row.RequestId, row.Books), Is.EqualTo((request.Value, ProvedBooks.Agree)));
    }

    [Test]
    public async Task A_repeat_is_told_what_the_first_recorded_whatever_the_books_are_now()
    {
        var account = await Books();
        var request = NewRequest();
        var run = await Recorded(Prove(request));

        Assert.That(await Prove(request), Is.EqualTo(new ProveBooksOutcome.AlreadyRecorded(run)));
        Assert.That(await Prove(request, askedBy: "ana"), Is.EqualTo(new ProveBooksOutcome.AlreadyRecorded(run)));
        await WriteBalance(account, "KeptBalance = 300.01");
        Assert.That(await Prove(request), Is.EqualTo(new ProveBooksOutcome.AlreadyRecorded(run)));

        Assert.That((await ProofRuns()).Count, Is.EqualTo(1));
        Assert.That((ProvingLog.Entries.Count, Meter.Recorded.Count), Is.EqualTo((1, 1)), "a repeat logs nothing and counts nothing");
    }

    [Test]
    public async Task Books_that_differ_are_recorded_with_how_many_and_a_later_run_does_not_take_it_back()
    {
        var account = await Books();
        await WriteBalance(account, "KeptBalance = 300.01");
        var posting = await Database.WritePosting(First, PostingLine.Of(Cash1, Side.Debit, NzdOf(25m)));

        var differs = await Recorded(Prove());

        Assert.That((differs.Found.Books, CountsOf(differs)), Is.EqualTo((ProvedBooks.Differ, (1, 1, 1))));
        Assert.That((await LastProofRun.Read(CancellationToken.None)), Is.EqualTo(differs));

        await Database.RemovePosting(posting);
        await WriteBalance(account, "KeptBalance = 300.00");
        var agrees = await Recorded(Prove());

        Assert.That(agrees.Found.Books, Is.EqualTo(ProvedBooks.Agree));
        Assert.That(agrees.Id.Value, Is.GreaterThan(differs.Id.Value));
        Assert.That((await ProofRuns()).Select(row => row.ProofRun()), Is.EqualTo(new[] { differs, agrees }));
        Assert.That((await LastProofRun.Read(CancellationToken.None)), Is.EqualTo(agrees));
    }

    [Test]
    public async Task Every_account_that_differs_is_counted()
    {
        await ACore();
        var content = new AccountContent(await Customer(), await Product(under: Deposits1));
        for (var n = 0; n < 101; n++)
        {
            await Account(content);
        }

        await Write("UPDATE core.AccountBalance SET KeptBalance = 0.01");

        Assert.That(CountsOf(await Recorded(Prove())), Is.EqualTo((0, 1, 101)));
    }

    [Test]
    public async Task One_account_that_differs_alone_makes_the_books_differ()
    {
        var account = await Books();
        await WriteBalance(account, "AmountOnHold = 1");

        var run = await Recorded(Prove());

        Assert.That((run.Found.Books, CountsOf(run)), Is.EqualTo((ProvedBooks.Differ, (0, 0, 1))));
    }

    [Test]
    public async Task The_books_are_proved_while_the_core_takes_no_business()
    {
        await Books();
        await StartAlone();

        Assert.That((await Recorded(Prove())).RunOn, Is.EqualTo(First));
    }

    [Test]
    public async Task A_core_with_no_business_date_has_no_books_to_prove()
    {
        await Empty();

        Assert.That(await Prove(), Is.EqualTo(new ProveBooksOutcome.NoBusinessDate()));
        Assert.That(await ProofRuns(), Is.Empty);
        Assert.That(await LastProofRun.Read(CancellationToken.None), Is.Null);
        Assert.That((ProvingLog.Entries.Count, Meter.Recorded.Count), Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task A_proof_run_is_of_the_business_date_on_which_it_is_made()
    {
        await Books();
        await OnDay(3);

        Assert.That((await Recorded(Prove())).RunOn, Is.EqualTo(Day(3)));
    }

    [Test]
    public async Task Two_at_once_under_one_request_id_make_one_proof_run()
    {
        await Books();
        var request = NewRequest();
        using var clock = new MeetingClock(Clock);

        var both = await MeetingClock.Both(() => Prove(request, time: clock), () => Prove(request, time: clock));

        var run = both.OfType<ProveBooksOutcome.Recorded>().Single().Run;
        Assert.That(both.OfType<ProveBooksOutcome.AlreadyRecorded>().Single().Run, Is.EqualTo(run));
        Assert.That((await ProofRuns()).Select(row => row.ProofRun()), Is.EqualTo(new[] { run }));
        Assert.That((ProvingLog.Entries.Count, Meter.Recorded.Count), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task Two_at_once_under_two_request_ids_make_two_proof_runs()
    {
        await Books();
        using var clock = new MeetingClock(Clock);

        var both = await MeetingClock.Both(() => Prove(time: clock), () => Prove(time: clock));

        Assert.That(both, Is.All.InstanceOf<ProveBooksOutcome.Recorded>());
        Assert.That((await ProofRuns()).Count, Is.EqualTo(2));
    }

    [Test]
    public async Task Every_proof_run_during_business_finds_that_the_books_agree()
    {
        await ACore();
        var (first, second) = (await AccountWith(200m), await AccountWith(200m));
        var business = Task.Run(async () =>
        {
            for (var n = 0; n < 100; n++)
            {
                await Posted(Credit(first, NzdOf(1m), Cash1));
                await Posted(Transfer(first, second, NzdOf(1m)));
            }
        });

        var runs = new List<ProofRun>();
        while (!business.IsCompleted || runs.Count == 0)
        {
            runs.Add(await Recorded(Prove()));
        }

        await business;
        Assert.That(runs.Select(run => (run.Found.Books, CountsOf(run))), Is.All.EqualTo((ProvedBooks.Agree, (0, 0, 0))), "the two proofs of a run are of one moment");
    }

    [Test]
    public async Task A_posting_does_not_wait_for_a_proof_run_that_is_held_open_in_its_picture()
    {
        var account = await Books();
        Task<ProveBooksOutcome> proving;
        await using (var held = await HeldTable.Take(Database, "core.AccountStateChange"))
        {
            proving = Prove(lockTimeout: Patient);
            await held.UntilOneWaits(proving);

            await Posted(Credit(account, NzdOf(1m), Cash1, lockTimeout: Brief));
        }

        Assert.That((await Recorded(proving)).Found.Books, Is.EqualTo(ProvedBooks.Agree), "the posting is not in its picture, whole");
    }

    [Test]
    public async Task A_proof_run_does_not_wait_for_an_account_that_is_held()
    {
        var account = await Books();
        await using (await HeldBalance.AsAPosting(Database, account))
        {
            await Recorded(Prove(lockTimeout: Brief));
        }
    }

    [Test]
    public async Task A_lock_that_is_not_granted_is_asked_for_three_times_and_then_later()
    {
        await Books();
        await using (await HeldLock.Take(Database, "MyBank.Core.BusinessDate", "Exclusive"))
        {
            Assert.That(await Prove(lockTimeout: Brief), Is.EqualTo(new ProveBooksOutcome.TryAgainLater()));
        }

        Assert.That(await ProofRuns(), Is.Empty);
        Assert.That((ProvingLog.Entries.Count, Meter.Recorded.Count), Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task A_proof_run_that_lost_a_lock_once_is_run_once_more_and_is_logged_and_counted_once()
    {
        await Books();
        await using var held = await HeldForOneRun.Take(Database, "core.ProofRun", Clock);

        var run = await Recorded(Prove(lockTimeout: Brief, time: held));

        Assert.That(held.Reads, Is.EqualTo(2), "the first run lost the lock, and the second did not");
        Assert.That((await ProofRuns()).Select(row => row.ProofRun()), Is.EqualTo(new[] { run }));
        Assert.That((ProvingLog.Entries.Count, Meter.Recorded.Count), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task The_entry_of_books_that_agree_says_who_asked_and_when()
    {
        await Books();
        var request = NewRequest();

        var run = await Recorded(Prove(request, askedBy: "ana"));

        Assert.That(ProvingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"The books agree, by the proof run {run.Id} on the business date 2027-03-01, for the request {request}, which ana sent."),
        }));
        Assert.That(Meter.Recorded, Is.EqualTo(new[] { (1L, "agree") }));
    }

    [Test]
    public async Task The_entry_of_books_that_differ_is_an_error_with_what_differs_and_no_amount_and_no_account()
    {
        var account = await Books();
        await WriteBalance(account, "KeptBalance = 300.01");
        await Database.WritePosting(First, PostingLine.Of(Cash1, Side.Debit, NzdOf(25m)));
        var request = NewRequest();

        var run = await Recorded(Prove(request));

        Assert.That(ProvingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Error, $"The books differ, by the proof run {run.Id} on the business date 2027-03-01, for the request {request}, which local sent. " +
                "Currencies that are not balanced: 1 (NZD). GL accounts that do not agree: 1 (2010-NZD). Accounts that differ: 1."),
        }));
        Assert.That(Meter.Recorded, Is.EqualTo(new[] { (1L, "differ") }));
    }

    [Test]
    public async Task What_does_not_differ_is_said_to_be_none()
    {
        var account = await Books();
        await WriteBalance(account, "AmountOnHold = 1");

        await Recorded(Prove());

        Assert.That(ProvingLog.Entries.Single().Message, Does.EndWith(
            "Currencies that are not balanced: 0 (none). GL accounts that do not agree: 0 (none). Accounts that differ: 1."));
    }

    [Test]
    public void No_date_is_asked_for()
    {
        var given = typeof(BooksProving).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).SelectMany(method => method.GetParameters()).ToList();

        Assert.That(given, Is.Not.Empty);
        Assert.That(given.Select(parameter => parameter.ParameterType), Has.None.EqualTo(typeof(BusinessDate)).And.None.EqualTo(typeof(DateOnly)).And.None.EqualTo(typeof(DateTimeOffset)));
    }
}
