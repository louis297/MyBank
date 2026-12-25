using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Eod.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Steps;

/// <summary>
/// The proof step (PE3 R19), the last of the list: it proves the books once for each business date that a run closes, while the date is closing and
/// after every other step. Books that differ do not stop the close. A difference is logged as an error, and makes core:books degraded.
/// </summary>
public sealed class ProofStep : IEodStep
{
    /// <summary>The name of the step.</summary>
    public static readonly StepName Called = StepName.Of("proveBooks");

    private readonly BooksProving _proving;

    public ProofStep(BooksProving proving) => _proving = proving;

    public StepName Name => Called;

    /// <summary>The request id under which EOD proves the books for a business date.</summary>
    public static RequestId RequestFor(BusinessDate date) => throw new NotImplementedException();

    public Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) => throw new NotImplementedException();
}
