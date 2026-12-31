using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The record of a batch (MG5 R9 and R12). That it has ended says that a load said so: the core does not know whether a batch is whole.
/// </summary>
/// <param name="Number">The batch number.</param>
/// <param name="Package">The package that it was begun with.</param>
/// <param name="AsAt">The day as at.</param>
/// <param name="Begun">That it was begun.</param>
/// <param name="Ended">That it ended, or null when it has not.</param>
public sealed record Batch(BatchNumber Number, PackageName Package, BusinessDate AsAt, BatchStep Begun, BatchStep? Ended);

/// <summary>The beginning or the end of a batch.</summary>
/// <param name="On">The business date.</param>
/// <param name="By">Who asked.</param>
/// <param name="At">The system time.</param>
public sealed record BatchStep(BusinessDate On, AskedBy By, DateTimeOffset At);
