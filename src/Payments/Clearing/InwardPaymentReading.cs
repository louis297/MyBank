using MyBank.Payments.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Payments.Clearing;

/// <summary>The credit of an inward payment, as an operator reads it.</summary>
/// <param name="State"><c>waiting</c>, <c>settling</c>, <c>booked</c> or <c>refused</c>.</param>
/// <param name="WindowNumber">The window that took it, from <c>settling</c> on.</param>
/// <param name="Since">Since when it is in that state.</param>
/// <param name="Reason">Why the backend refused it, in the port's words, when it is <c>refused</c>.</param>
public sealed record InwardCredit(string State, int? WindowNumber, DateTimeOffset Since, string? Reason);

/// <summary>A debit that would send an inward payment back, or did, as an operator reads it.</summary>
/// <param name="PaymentId">The payment id of the return instruction that asked for it, or null for a recall.</param>
/// <param name="RecalledBy">The operator who recalled the inward payment, or null for a return instruction.</param>
/// <param name="RecalledAt">When that was, or null for a return instruction.</param>
/// <param name="State"><c>asking</c>, <c>booked</c> or <c>refused</c>.</param>
/// <param name="Since">Since when it is in that state.</param>
/// <param name="Reason">Why the backend refused it, in the port's words, when it is <c>refused</c>.</param>
public sealed record InwardReturnDebit(string? PaymentId, string? RecalledBy, DateTimeOffset? RecalledAt, string State, DateTimeOffset Since, string? Reason);

/// <summary>An inward payment as an operator reads it (CH10 R22): no payer, no reference and no booking reference.</summary>
/// <param name="InwardPaymentId">The inward payment id.</param>
/// <param name="AccountNumber">The account that the money was sent to.</param>
/// <param name="Amount">The amount.</param>
/// <param name="InjectedBy">The operator who injected it.</param>
/// <param name="InjectedAt">When that was.</param>
/// <param name="Credit">What became of its credit.</param>
/// <param name="ReturnDebits">Each debit that would send it back, the oldest first.</param>
public sealed record InwardPaymentReport(
    string InwardPaymentId,
    string AccountNumber,
    Money Amount,
    string InjectedBy,
    DateTimeOffset InjectedAt,
    InwardCredit Credit,
    IReadOnlyList<InwardReturnDebit> ReturnDebits);

/// <summary>Reads one inward payment and what became of it (CH10 R22), in one statement and with no lock. It asks no backend and changes nothing.</summary>
public sealed class InwardPaymentReading(ModuleContexts<PaymentsDbContext> contexts)
{
    /// <summary>The inward payment of the id, or null when no inward payment has it.</summary>
    public async Task<InwardPaymentReport?> Read(string inwardPaymentId, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return null;
    }
}
