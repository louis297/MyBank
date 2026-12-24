using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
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
public sealed class BooksProving(
    ModuleTransactions transactions,
    TrialBalanceReading trialBalances,
    SubledgerComparing comparing,
    BusinessDateTaking taking,
    TimeProvider time,
    IMeterFactory meters,
    ILogger<BooksProving> logger)
{
    /// <summary>The counter of the proof runs that were recorded.</summary>
    public const string RunsCounter = "mybank.core.proof_runs";

    /// <summary>The attribute that says what the proof run says of the books.</summary>
    public const string BooksAttribute = "books";

    /// <summary>Proves the books, once for a request id.</summary>
    public Task<ProveBooksOutcome> Prove(RequestId request, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions} {trialBalances} {comparing} {taking} {time} {meters} {logger}");
}
