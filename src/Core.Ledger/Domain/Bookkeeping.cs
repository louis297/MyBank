using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>The rules of bookkeeping that a posting is held to (ADR 0008 points 1 to 7, CL3 R14).</summary>
public static class Bookkeeping
{
    private const int FewestLines = 2;

    /// <summary>The currencies in which the debits do not add up to the credits, in the order of their codes. None when the lines balance.</summary>
    public static IReadOnlyList<Currency> Unbalanced(IReadOnlyList<PostingLine> lines) =>
        throw new NotImplementedException();

    /// <summary>The first reason to refuse the lines, looked for in the lines alone and then against the chart, or null when there is none.</summary>
    /// <param name="lines">The lines, in the order of their places.</param>
    /// <param name="chart">The GL accounts of the chart that the lines name, by their numbers.</param>
    public static RefusalReason? ReasonToRefuse(IReadOnlyList<PostingLine> lines, IReadOnlyDictionary<GlAccountNumber, GlAccountContent> chart) =>
        throw new NotImplementedException();
}
