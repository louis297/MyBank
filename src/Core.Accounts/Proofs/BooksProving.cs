using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Eod;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Proofs;

/// <summary>What proving the books gave (CL6 R10).</summary>
public abstract record ProveBooksOutcome
{
    private ProveBooksOutcome()
    {
    }

    /// <summary>The books were proved, and what was found is recorded. That they differ is an answer too.</summary>
    public sealed record Recorded(ProofRun Run) : ProveBooksOutcome;

    /// <summary>The request id has a proof run, which is given as it was recorded. The books were not proved again.</summary>
    public sealed record AlreadyRecorded(ProofRun Run) : ProveBooksOutcome;

    /// <summary>The core has no business date, and so no books.</summary>
    public sealed record NoBusinessDate : ProveBooksOutcome;

    /// <summary>The store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : ProveBooksOutcome;
}

/// <summary>
/// The use case that proves the books (CL6 R10 to R13, ADR 0008 point 40): it makes the trial balance and the comparison over one picture, and
/// records what they found. It is no business: it goes on while the core takes none, it takes no lock on an account, and nothing is held up by
/// what it finds. Books that differ are logged as an error, which is the alert.
/// </summary>
public sealed class BooksProving
{
    /// <summary>The counter of the proof runs that were recorded.</summary>
    public const string RunsCounter = "mybank.core.proof_runs";

    /// <summary>The attribute that says what the proof run says of the books.</summary>
    public const string BooksAttribute = "books";

    private readonly ModuleTransactions _transactions;
    private readonly TrialBalanceReading _trialBalances;
    private readonly SubledgerComparing _comparing;
    private readonly BusinessDateTaking _taking;
    private readonly TimeProvider _time;
    private readonly Counter<long> _runs;
    private readonly ILogger<BooksProving> _logger;

    public BooksProving(
        ModuleTransactions transactions,
        TrialBalanceReading trialBalances,
        SubledgerComparing comparing,
        BusinessDateTaking taking,
        TimeProvider time,
        IMeterFactory meters,
        ILogger<BooksProving> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);
        (_transactions, _trialBalances, _comparing, _taking, _time, _logger) = (transactions, trialBalances, comparing, taking, time, logger);
        _runs = meters.Create(EodTick.MeterName).CreateCounter<long>(RunsCounter, description: "Proof runs of the new core's books that were recorded.");
    }

    /// <summary>Proves the books, once for a request id.</summary>
    public async Task<ProveBooksOutcome> Prove(RequestId request, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(askedBy);
        if (await _transactions.Picture((picture, token) => Before(picture, request, token), cancellationToken) is { } before)
        {
            return new ProveBooksOutcome.AlreadyRecorded(before);
        }

        var proofs = await _transactions.Picture(MakeProofs, cancellationToken);
        if (await _transactions.RecordOnce((transaction, token) => Record(transaction, request, proofs.Found, askedBy, token), cancellationToken)
            is not UseCaseOutcome<ProveBooksOutcome>.Done { Value: var outcome })
        {
            return new ProveBooksOutcome.TryAgainLater();
        }

        if (outcome is ProveBooksOutcome.Recorded { Run: var run })
        {
            _runs.Add(1, new KeyValuePair<string, object?>(BooksAttribute, run.Found.Books.Word()));
            Log(run, request, askedBy, proofs);
        }

        return outcome;
    }

    /// <summary>The two proofs, of one picture and from one trial balance.</summary>
    private async Task<Proofs> MakeProofs(ModuleTransaction picture, CancellationToken cancellationToken)
    {
        var trialBalance = await _trialBalances.AsTheBooksStand(picture, cancellationToken);
        return new Proofs(trialBalance, await _comparing.Compare(picture, trialBalance, cancellationToken));
    }

    private async Task<ProveBooksOutcome> Record(ModuleTransaction transaction, RequestId request, ProofFindings found, AskedBy askedBy, CancellationToken cancellationToken)
    {
        // It goes on when the date is closing or due: proving the books is not business.
        var businessDate = await _taking.Take(transaction, cancellationToken) switch
        {
            TakeBusinessDateOutcome.Taken taken => taken.Date,
            TakeBusinessDateOutcome.NotTakingBusiness not => not.Date,
            var other => throw new InvalidOperationException($"Taking the business date gave {other}."),
        };
        if (businessDate is not { } runOn)
        {
            return new ProveBooksOutcome.NoBusinessDate();
        }

        // Another request may have recorded one while this one read the books. What this one found is dropped then.
        if (await Before(transaction, request, cancellationToken) is { } before)
        {
            return new ProveBooksOutcome.AlreadyRecorded(before);
        }

        await using var context = transaction.AccountsContext();
        var row = new ProofRunRecord
        {
            RequestId = request.Value,
            RunOn = runOn,
            Books = found.Books,
            UnbalancedCurrencies = found.UnbalancedCurrencies,
            DifferingGlAccounts = found.DifferingGlAccounts,
            DifferingAccounts = found.DifferingAccounts,
            RunBy = askedBy.Name,
            RunAt = _time.GetUtcNow(),
        };
        context.ProofRuns.Add(row);
        await context.SaveChangesAsync(cancellationToken);
        return new ProveBooksOutcome.Recorded(row.ProofRun());
    }

    /// <summary>The proof run that holds the request id, or null.</summary>
    private static async Task<ProofRun?> Before(ModuleTransaction transaction, RequestId request, CancellationToken cancellationToken)
    {
        await using var context = transaction.AccountsContext();
        return (await context.ProofRuns.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == request.Value, cancellationToken))?.ProofRun();
    }

    private void Log(ProofRun run, RequestId request, AskedBy askedBy, Proofs proofs)
    {
        if (run.Found.Books == ProvedBooks.Agree)
        {
            _logger.LogInformation(
                "The books agree, by the proof run {ProofRunId} on the business date {BusinessDate}, for the request {RequestId}, which {AskedBy} sent.",
                run.Id.Value, run.RunOn, request.Value, askedBy.Name);
            return;
        }

        _logger.LogError(
            "The books differ, by the proof run {ProofRunId} on the business date {BusinessDate}, for the request {RequestId}, which {AskedBy} sent. " +
            "Currencies that are not balanced: {UnbalancedCurrencies} ({Currencies}). GL accounts that do not agree: {DifferingGlAccounts} ({GlAccountNumbers}). Accounts that differ: {DifferingAccounts}.",
            run.Id.Value,
            run.RunOn,
            request.Value,
            askedBy.Name,
            run.Found.UnbalancedCurrencies,
            OrNone(proofs.TrialBalance.Unbalanced.Select(currency => currency.Code)),
            run.Found.DifferingGlAccounts,
            OrNone(proofs.Comparison.GlAccounts.Where(its => !its.Agrees).Select(its => its.GlAccount.Value)),
            run.Found.DifferingAccounts);
    }

    private static string OrNone(IEnumerable<string> names) => string.Join(", ", names.DefaultIfEmpty("none"));

    private sealed record Proofs(TrialBalance TrialBalance, SubledgerComparison Comparison)
    {
        public ProofFindings Found { get; } =
            ProofFindings.Of(TrialBalance.Unbalanced.Count, Comparison.GlAccounts.Count(its => !its.Agrees), Comparison.DifferingAccounts);
    }
}
