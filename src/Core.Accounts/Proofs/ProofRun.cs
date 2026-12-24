using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Proofs;

/// <summary>A proof run as it was recorded (CL6 R9): what the books were when it was made. A later one does not take it back.</summary>
/// <param name="Id">The proof run id.</param>
/// <param name="RunOn">The business date on which it was made.</param>
/// <param name="Found">What it found.</param>
/// <param name="RunBy">The name of who asked for it.</param>
/// <param name="RunAt">The system time at which it was recorded.</param>
public sealed record ProofRun(ProofRunId Id, BusinessDate RunOn, ProofFindings Found, string RunBy, DateTimeOffset RunAt);
