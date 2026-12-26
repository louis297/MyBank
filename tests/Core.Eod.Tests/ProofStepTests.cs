using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Eod.Tests;

/// <summary>PE3 R19: the last step of the list, which proves the books once for each date that a run closes.</summary>
public sealed class ProofStepTests : EodFixture
{
    private const string ProofRequest = "EOD-PROOF-2027-03-01";

    private static readonly BusinessDate Second = First.AddDays(1);

    [Test]
    public void Its_request_id_names_the_date()
    {
        Assert.That(ProofStep.RequestFor(First).Value, Is.EqualTo(ProofRequest));
        Assert.That(ProofStep.RequestFor(BusinessDate.Of(9999, 12, 31)).Value, Is.EqualTo("EOD-PROOF-9999-12-31"));
    }

    [Test]
    public async Task Books_that_agree_are_proved_once_on_the_date_while_it_is_closing()
    {
        await WithMoney();

        Assert.That(await Run(First, OfTheHosts()), Is.EqualTo(Closed(Second)));

        Assert.That(await RecordedOf(First), Is.EqualTo(FiveSteps()));
        var proof = (await ProofRuns()).Single();
        Assert.That((proof.RequestId, proof.RunOn, proof.RunBy, proof.Books), Is.EqualTo((ProofRequest, First, "eod", ProvedBooks.Agree)));
    }

    [Test]
    public async Task It_is_the_last_step_of_the_list()
    {
        await Empty();

        Assert.That(OfTheHosts().Select(step => step.Name.Value), Is.EqualTo(new[] { "payInterest", "accrueInterest", "adjustInterest", "makeDormant", "proveBooks" }));
    }

    [Test]
    public async Task Run_again_after_the_proof_run_was_recorded_it_proves_nothing_twice()
    {
        await WithMoney();
        var steps = OfTheHosts();
        await Closing().Start(First, CancellationToken.None);
        await EndTheStepsBeforeTheProof(First);
        await RunRecord().Begin(First, StepName.Of("proveBooks"), CancellationToken.None);
        Assert.That(await new ProofStep(Proving()).Run(First, CancellationToken.None, CancellationToken.None), Is.EqualTo(new StepOutcome.Ended(StepCount.Of(0))));
        Assert.That(await ProofRuns(), Has.Count.EqualTo(1));

        Assert.That(await Run(First, steps), Is.EqualTo(Closed(Second)));

        Assert.That(await ProofRuns(), Has.Count.EqualTo(1));
        Assert.That(await RecordedOf(First), Is.EqualTo(FiveSteps()));
    }

    [Test]
    public async Task Books_that_differ_do_not_stop_the_close()
    {
        var account = await WithMoney();
        WroteWrongRows = true;
        await Scalar(
            Database.Owner,
            $"UPDATE core.AccountBalance SET KeptBalance = 500.01 WHERE AccountId = (SELECT AccountId FROM core.Account WHERE AccountNumber = N'{account}')");

        Assert.That(await Run(First, OfTheHosts()), Is.EqualTo(Closed(Second)));

        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
        Assert.That(await ProofRuns(), Has.Count.EqualTo(1));
        var proof = (await ProofRuns())[0];
        Assert.That((proof.Books, proof.UnbalancedCurrencies, proof.DifferingGlAccounts, proof.DifferingAccounts), Is.EqualTo((ProvedBooks.Differ, 0, 1, 1)));
        Assert.That(await RecordedOf(First), Is.EqualTo(FiveSteps(proved: 2)));
        Assert.That(ProvingLog.At(LogLevel.Error), Has.Count.EqualTo(1));
        Assert.That(ProvingLog.At(LogLevel.Error)[0].Message, Does.StartWith("The books differ, by the proof run 1 on the business date 2027-03-01, for the request EOD-PROOF-2027-03-01, which eod sent."));
        Assert.That(await BooksCheck(), Is.EqualTo(HealthStatus.Degraded));
        Assert.That(await SubledgerBooks.Problems(Database), Is.Not.Empty);
    }

    [TestCase("2027-03-01", "local")]
    [TestCase("2027-02-28", "eod")]
    public async Task A_proof_run_under_its_request_id_that_is_not_its_own_stops_the_run(string runOn, string runBy)
    {
        await WithMoney();
        Assert.That(
            await ErrorOf(
                Database.Core,
                "INSERT core.ProofRun (RequestId, RunOn, Books, UnbalancedCurrencies, DifferingGlAccounts, DifferingAccounts, RunBy, RunAt) " +
                $"VALUES (N'{ProofRequest}', '{runOn}', N'agree', 0, 0, 0, N'{runBy}', '2027-03-01T02:00:00Z')"),
            Is.Null);

        Assert.That(await Run(First, OfTheHosts()), Is.EqualTo(Stopped("proveBooks", StoppedReason.Failed)));

        await IsClosing(First);
        Assert.That(await RecordedOf(First), Is.EqualTo(FiveSteps(proved: null)));
        Assert.That(RunLog.At(LogLevel.Error)[0].Exception!.Message, Does.Contain($"on {runOn}").And.Contain(runBy));
    }

    [Test]
    public async Task Without_the_lock_on_the_business_date_it_is_told_to_try_again_later()
    {
        await WithMoney();
        await Closing().Start(First, CancellationToken.None);
        await EndTheStepsBeforeTheProof(First);
        var heldUp = new HeldUpStep(new ProofStep(Proving(Short)), () => HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive"));

        Assert.That(await Run(First, heldUp), Is.EqualTo(Stopped("proveBooks", StoppedReason.TryAgainLater)));

        await IsClosing(First);
        Assert.That(await ProofRuns(), Is.Empty);
        Assert.That(await Run(First, OfTheHosts()), Is.EqualTo(Closed(Second)));
    }

    [Test]
    public async Task In_a_core_with_no_business_date_it_throws()
    {
        await Empty();

        await Assert.ThatAsync(() => new ProofStep(Proving()).Run(First, CancellationToken.None, CancellationToken.None), Throws.InvalidOperationException);
    }

    [Test]
    public async Task The_books_prove_between_two_pages_of_another_step()
    {
        await WithMoney();
        var posting = await Posting();
        posting.Waits = new WaitingPage(2);
        var run = Run(First, [posting, .. OfTheHosts()]);
        await posting.Waits.Came;

        var proved = await Proving().Prove(AccountsFixtures.RequestId(), AskedBy.Of("local"), CancellationToken.None);

        posting.Waits.GoOn();
        Assert.That(await run, Is.EqualTo(Closed(Second)));
        Assert.That(proved, Is.InstanceOf<ProveBooksOutcome.Recorded>());
        Assert.That(((ProveBooksOutcome.Recorded)proved).Run.Found.Books, Is.EqualTo(ProvedBooks.Agree));
        Assert.That((await ProofRuns()).Select(proof => (proof.RunBy, proof.RunOn)), Is.EqualTo(new[] { ("local", First), ("eod", First) }));
    }

    /// <summary>A core in fast-forward with a customer, whose account holds 500.00 NZD.</summary>
    private async Task<AccountNumber> WithMoney()
    {
        await InFastForward("NZD");
        return await Database.OpenAccountWith(Money.Of(500m, Nzd), clock: Clock);
    }

    /// <summary>What core:books says, made as a host makes it.</summary>
    private async Task<HealthStatus> BooksCheck()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Core"] = Database.Core, ["Bank:TimeZone"] = "Pacific/Auckland" })
            .Build();
        await using var services = new ServiceCollection()
            .AddLogging(logging => logging.ClearProviders())
            .AddSingleton<TimeProvider>(Clock)
            .AddLedger(configuration)
            .AddAccounts(configuration)
            .AddBooksHealthCheck()
            .BuildServiceProvider();
        return (await services.GetRequiredService<HealthCheckService>().CheckHealthAsync()).Entries["core:books"].Status;
    }

    /// <summary>A step that is run while the test holds a lock.</summary>
    private sealed class HeldUpStep(IEodStep step, Func<Task<HeldLock>> hold) : IEodStep
    {
        public StepName Name => step.Name;

        public async Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken)
        {
            await using (await hold())
            {
                return await step.Run(date, stopAsked, cancellationToken);
            }
        }
    }
}
