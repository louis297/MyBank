using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Platform.Operator;

namespace MyBank.Core.Accounts.Proofs;

/// <summary>
/// The operator routes of the comparison and of a proof run (CL6 R16), which are part of <see cref="OperatorRoutes.Table"/>. The POST is
/// harmless to repeat by its request id, which is all that it is given.
/// </summary>
internal static class ProofRoutes
{
    /// <summary>What a request id of EOD's begins with (PE3 R20). A run proves the books under one that names its date, so no operator may take it first.</summary>
    private const string EodPrefix = "EOD-";

    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // CL6 R7 and R8: compares the subledger with the GL.
        new("GET", "/operator/core/subledger-comparison", [], Compare),

        // CL6 R10: proves the books, and records what was found.
        new("POST", "/operator/core/proof-runs", [new(RouteValues.RequestIdField, required: true, OperatorFieldType.String)], Prove),
    ];

    private static async Task<OperatorAnswer> Compare(OperatorRequest request, CancellationToken cancellationToken)
    {
        var comparison = await request.Services.GetRequiredService<SubledgerComparing>().Compare(cancellationToken);
        return new OperatorAnswer.Result(new
        {
            outcome = "found",
            agrees = comparison.Agrees,
            glAccounts = comparison.GlAccounts.Select(its => new
            {
                glAccountNumber = its.GlAccount.Value,
                currency = its.Currency.Code,
                accounts = its.Accounts,
                keptBalances = AmountBody.Of(its.KeptBalances),
                glBalance = AmountBody.Of(its.GlBalance),
                difference = AmountBody.Of(its.Difference),
                agrees = its.Agrees,
            }),
            differingAccounts = comparison.DifferingAccounts,
            accounts = comparison.Accounts.Select(DifferingAccountBody.Of),
        });
    }

    private static async Task<OperatorAnswer> Prove(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!RequestId.TryOf(RouteValues.TextOf(request, RouteValues.RequestIdField), out var id))
        {
            return RouteValues.NoRequestId();
        }

        if (id.Value.StartsWith(EodPrefix, StringComparison.Ordinal))
        {
            return new OperatorAnswer.Invalid($"{RouteValues.Field(RouteValues.RequestIdField)} begins with {EodPrefix}, as the request ids of EOD do. Another one is needed.");
        }

        return await request.Services.GetRequiredService<BooksProving>().Prove(id, AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            ProveBooksOutcome.Recorded recorded => Result("recorded", recorded.Run),
            ProveBooksOutcome.AlreadyRecorded already => Result("alreadyRecorded", already.Run),
            ProveBooksOutcome.NoBusinessDate => new OperatorAnswer.Result(new { outcome = "noBusinessDate" }),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static OperatorAnswer.Result Result(string outcome, ProofRun run) => new(new
    {
        outcome,
        proofRunId = run.Id.ToString(),
        books = run.Found.Books.Word(),
        runDate = run.RunOn.ToString(),
        runBy = run.RunBy,
        runDateTime = InstantText.Of(run.RunAt),
        unbalancedCurrencies = run.Found.UnbalancedCurrencies,
        differingGlAccounts = run.Found.DifferingGlAccounts,
        differingAccounts = run.Found.DifferingAccounts,
    });

    /// <summary>An account that differs, on the wire. The number is left out when no account has the id, and the figures when there was nothing to compare.</summary>
    private sealed record DifferingAccountBody(
        string AccountId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccountNumber,
        string GlAccountNumber,
        IEnumerable<string> Differences,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AmountBody? KeptBalance,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AmountBody? LinesBalance,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AmountBody? AmountOnHold,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AmountBody? HoldsInPlace)
    {
        public static DifferingAccountBody Of(DifferingAccount account) => new(
            account.Id.ToString(),
            account.Number?.Value,
            account.GlAccount.Value,
            account.Differences.Select(difference => difference.Word()),
            account.Figures is { } figures ? AmountBody.Of(figures.KeptBalance) : null,
            account.Figures is { } lines ? AmountBody.Of(lines.LinesBalance) : null,
            account.Figures is { } onHold ? AmountBody.Of(onHold.AmountOnHold) : null,
            account.Figures is { } holds ? AmountBody.Of(holds.HoldsInPlace) : null);
    }
}
