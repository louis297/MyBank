using MyBank.Backends.Port.Domain;

namespace MyBank.Backends.Port;

/// <summary>
/// The reading side of the port for an account's activity (CH2 R16, R18 and R25): its items after an intake
/// position, in pages, with the backend's balance on the last page.
/// </summary>
public interface IBackendActivity
{
    /// <summary>The backend's name, as every source reference it gives carries it (R19).</summary>
    string Name { get; }

    /// <summary>
    /// The activity of the account after the position, or from its first activity when there is none. An exception
    /// that leaves this call is a fault of the adapter, not an answer (R25).
    /// </summary>
    Task<ActivityAnswer> ActivityAfter(AccountNumber account, IntakePosition? position, CancellationToken cancellationToken);
}
