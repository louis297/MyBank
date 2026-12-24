using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Core.Accounts.Proofs;

namespace MyBank.Core.Accounts.Health;

/// <summary>
/// The health check core:books (CL6 R14): what the last proof run says of the books, however long ago it was made. It reads that one row and
/// adds nothing up. It is healthy when there is no proof run and when the books agree; degraded when they differ, until a later proof run says
/// that they agree; and unhealthy when the store did not answer within 5 seconds.
/// </summary>
public sealed class BooksHealthCheck(LastProofRunReading reading) : IHealthCheck
{
    public const string Name = "core:books";

    /// <summary><c>notProved</c>, <c>agree</c> or <c>differ</c>. With <c>notProved</c> there is no other field.</summary>
    public const string BooksField = "books";

    public const string NotProved = "notProved";
    public const string ProofRunIdField = "proofRunId";

    /// <summary>The business date of the proof run.</summary>
    public const string RunDateField = "runDate";

    public const string UnbalancedCurrenciesField = "unbalancedCurrencies";
    public const string DifferingGlAccountsField = "differingGlAccounts";
    public const string DifferingAccountsField = "differingAccounts";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException($"{reading}");
}
