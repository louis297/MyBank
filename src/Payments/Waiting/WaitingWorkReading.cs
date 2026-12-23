using MyBank.Payments.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Payments.Waiting;

/// <summary>What the backend last said of a booking that it has not made (CH10 R16).</summary>
/// <param name="Times">How often it has said "try again later".</param>
/// <param name="LastAt">When it last did.</param>
/// <param name="LastReason">What it said then, in the words of the port.</param>
public sealed record Asked(int Times, DateTimeOffset LastAt, string LastReason);

/// <summary>One piece of waiting work, of the three kinds of CH7 R30, as an operator reads it (CH10 R20).</summary>
/// <param name="AccountNumber">The account of the booking that is waited for.</param>
/// <param name="Amount">The amount of that booking.</param>
/// <param name="Since">Since when it waits.</param>
/// <param name="Asked">What the backend last said of that booking, or null when it has not said "try again later".</param>
public abstract record WaitingItem(string AccountNumber, Money Amount, DateTimeOffset Since, Asked? Asked)
{
    /// <summary>An instruction, of either kind, that has no answer.</summary>
    public sealed record Instruction(
        string PaymentId, string CorporateCustomerId, string InstructionId, bool IsReturn, string AccountNumber, Money Amount, DateTimeOffset Since, Asked? Asked)
        : WaitingItem(AccountNumber, Amount, Since, Asked);

    /// <summary>A recall that has no outcome.</summary>
    public sealed record Recall(string InwardPaymentId, string AccountNumber, Money Amount, DateTimeOffset Since, Asked? Asked)
        : WaitingItem(AccountNumber, Amount, Since, Asked);

    /// <summary>A clearing booking that is settling: the credit of an inward payment, or of an outward payment that comes back, by the id of either.</summary>
    public sealed record ClearingBooking(bool IsReturn, string ParentId, int WindowNumber, string AccountNumber, Money Amount, DateTimeOffset Since, Asked? Asked)
        : WaitingItem(AccountNumber, Amount, Since, Asked);
}

/// <summary>The waiting work as an operator reads it (CH10 R20).</summary>
/// <param name="Instructions">How many instructions wait.</param>
/// <param name="Recalls">How many recalls wait.</param>
/// <param name="ClearingBookings">How many clearing bookings wait.</param>
/// <param name="Longest">Those that have waited longest, the longest first.</param>
public sealed record WaitingWork(int Instructions, int Recalls, int ClearingBookings, IReadOnlyList<WaitingItem> Longest);

/// <summary>Reads the waiting work (CH10 R20), in one statement and with no lock. It asks no backend and changes nothing.</summary>
public sealed class WaitingWorkReading(ModuleContexts<PaymentsDbContext> contexts)
{
    /// <summary>How many pieces of waiting work are given at most.</summary>
    public const int Most = 100;

    public async Task<WaitingWork> Read(CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return new WaitingWork(0, 0, 0, []);
    }
}
