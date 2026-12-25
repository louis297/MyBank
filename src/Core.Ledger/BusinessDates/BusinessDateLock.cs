using MyBank.Platform;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>
/// The business date lock (ADR 0003 point 22, CL1 R9). Every change of the new core takes it in shared mode, by taking the business
/// date, or by taking the closing date when the change is EOD's (PE3 R5). The three writes that change the state of the business date take it in exclusive mode. It is the first lock that a
/// transaction takes, and is let go with it.
/// </summary>
public static class BusinessDateLock
{
    public const string Name = "MyBank.Core.BusinessDate";

    internal static Task Take(ModuleTransaction transaction, TransactionLockMode mode, CancellationToken cancellationToken) =>
        transaction.Lock(Name, mode, cancellationToken);
}
