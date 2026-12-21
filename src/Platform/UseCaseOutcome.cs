namespace MyBank.Platform;

/// <summary>What running a use case gave (CH2 R9): its value, or "try again later" after three runs that lost a lock.</summary>
public abstract record UseCaseOutcome<T>
{
    private UseCaseOutcome()
    {
    }

    /// <summary>The use case ran to its end and committed.</summary>
    public sealed record Done(T Value) : UseCaseOutcome<T>;

    /// <summary>Each of its three runs lost a deadlock or waited past the lock time-out. Nothing of them stayed.</summary>
    public sealed record TryAgainLater : UseCaseOutcome<T>;
}
