using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;

namespace MyBank.Core.Ledger.Postings;

/// <summary>What a use case of a GL posting gives (CL3 R20).</summary>
public abstract record GlPostingOutcome
{
    private GlPostingOutcome()
    {
    }

    /// <summary>What the posting engine answered. It is never that the core is not taking business.</summary>
    public sealed record Answered(PostingOutcome Outcome) : GlPostingOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : GlPostingOutcome;
}

/// <summary>
/// The two use cases of a posting that touches only GL accounts, which may go to the ledger directly (CL3 R20, ADR 0001 point 19). Each
/// runs the posting engine in a module transaction of its own. Neither can name an account.
/// </summary>
public sealed class GlPostings(ModuleTransactions transactions, PostingEngine engine, ILogger<GlPostings> logger)
{
    /// <summary>Makes a GL posting, whose kind is a movement.</summary>
    public Task<GlPostingOutcome> Post(
        PostingReference reference, IReadOnlyList<PostingLine> lines, Narrative? narrative, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions} {engine} {logger}");

    /// <summary>Makes the reversal of a posting, none of whose lines names an account.</summary>
    public Task<GlPostingOutcome> Reverse(
        PostingReference reference, PostingId reverses, Narrative? narrative, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions} {engine} {logger}");
}
