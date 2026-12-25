using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Steps;

/// <summary>
/// The proof step (PE3 R19), the last of the list: it proves the books once for each business date that a run closes, while the date is closing and
/// after every other step. Books that differ do not stop the close. A difference is logged as an error, and makes core:books degraded.
/// </summary>
public sealed class ProofStep(BooksProving proving) : IEodStep
{
    /// <summary>The name of the step.</summary>
    public static readonly StepName Called = StepName.Of("proveBooks");

    private static readonly AskedBy Eod = AskedBy.Of("eod");

    public StepName Name => Called;

    /// <summary>The request id under which EOD proves the books for a business date.</summary>
    public static RequestId RequestFor(BusinessDate date) => RequestId.Of($"EOD-PROOF-{date}");

    public async Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) =>
        await proving.Prove(RequestFor(date), Eod, cancellationToken) switch
        {
            ProveBooksOutcome.Recorded recorded => Ended(date, recorded.Run),
            ProveBooksOutcome.AlreadyRecorded already => Ended(date, already.Run),
            ProveBooksOutcome.TryAgainLater => new StepOutcome.TryAgainLater(),
            var other => throw new InvalidOperationException($"The books could not be proved for the close of {date}: {other}."),
        };

    /// <summary>The count of the proof run, which is the date's own: a proof run of another date, or of somebody else, says nothing about this close.</summary>
    private static StepOutcome.Ended Ended(BusinessDate date, ProofRun run) =>
        run.RunOn == date && run.RunBy == Eod.Name
            ? new StepOutcome.Ended(StepCount.Of((long)run.Found.UnbalancedCurrencies + run.Found.DifferingGlAccounts + run.Found.DifferingAccounts))
            : throw new InvalidOperationException(
                $"The request id {RequestFor(date)} has the proof run {run.Id}, which was made on {run.RunOn} and asked for by {run.RunBy}, and not on {date} by {Eod.Name}.");
}
