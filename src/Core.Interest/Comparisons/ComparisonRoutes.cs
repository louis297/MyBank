using Microsoft.Extensions.DependencyInjection;
using MyBank.Platform.Operator;

namespace MyBank.Core.Interest.Comparisons;

/// <summary>The operator route of the comparison of interest (PE2 R33), which is part of <see cref="OperatorRoutes.Table"/>. It changes nothing.</summary>
internal static class ComparisonRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R30: compares what the GL owes as interest with what the accounts have accrued.
        new("GET", "/operator/core/interest-comparison", [], Compare),
    ];

    private static async Task<OperatorAnswer> Compare(OperatorRequest request, CancellationToken cancellationToken)
    {
        var comparison = await request.Services.GetRequiredService<InterestComparing>().Compare(cancellationToken);
        return new OperatorAnswer.Result(new
        {
            interest = comparison.Agrees ? "agree" : "differ",
            glAccounts = comparison.GlAccounts.Select(its => new
            {
                glAccountNumber = its.GlAccount.Value,
                glBalance = AmountBody.Of(its.GlBalance),
                accruedInterest = AmountBody.Of(its.AccruedInterest),
                difference = AmountBody.Of(its.Difference),
                agrees = its.Agrees,
            }),
            differingAccounts = comparison.DifferingAccounts,
            differingAccountNumbers = comparison.DifferingAccountNumbers.Select(number => number.Value),
        });
    }
}
