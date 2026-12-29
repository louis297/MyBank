using MyBank.Backends.NewCore.Domain;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using AccountNumber = MyBank.Backends.Port.Domain.AccountNumber;

namespace MyBank.Backends.NewCore;

/// <summary>
/// The new-core adapter (MG1): the backend port over the public interface of Core.Accounts and Core.Ledger, in the process of the core. It remembers nothing
/// from one call to the next (R1).
/// </summary>
public sealed class NewCoreBackend : IBackendActivity
{
    /// <summary>The name of this backend, in the configuration and in every source reference (R4).</summary>
    public const string BackendName = LineItem.Backend;

    private readonly ActivityReading _activity;

    /// <param name="lines">The core's read of the lines of an account with its balance.</param>
    /// <param name="rule">The account number rule that the core is composed with.</param>
    /// <param name="error">Writes a line to the host's log at level Error: what a person has to look at (R26).</param>
    public NewCoreBackend(AccountLinesReading lines, IAccountNumberRule rule, Action<string> error) => _activity = new ActivityReading(lines, rule, error);

    public string Name => BackendName;

    /// <summary>The posting lines of the account after the position, or from its first, as a page of the port (R8 to R19).</summary>
    public Task<ActivityAnswer> ActivityAfter(AccountNumber account, IntakePosition? position, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        var after = LinePosition.Of(position);
        return StoreFailure.Answered(() => _activity.After(account, after, cancellationToken), reason => new ActivityAnswer.Unreachable(reason), cancellationToken);
    }
}
