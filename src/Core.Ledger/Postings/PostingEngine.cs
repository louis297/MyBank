using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>
/// The posting engine (CL3 R13): the only code of the bank that writes a posting. It works in the module transaction of the
/// use case that calls it, commits nothing and rolls nothing back, and logs nothing: that is for the use case, once its transaction
/// has committed.
/// </summary>
/// <remarks>
/// It takes the business date itself, whatever its caller took before, and books on no other date: a caller gives none.
/// </remarks>
public sealed class PostingEngine(BusinessDateTaking taking, TimeProvider time)
{
    /// <summary>Records a posting whole or not at all.</summary>
    public Task<PostingOutcome> Post(ModuleTransaction transaction, PostingAsked asked, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{taking} {time}");
}
