using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>A hold that was in place on an account where it was kept before, as a load brings it (MG3 R14 and R17).</summary>
public sealed record HoldToTakeOn
{
    /// <summary>Throws when the money is not above zero.</summary>
    public HoldToTakeOn(Money money, StatedReason reason)
    {
        ArgumentNullException.ThrowIfNull(money);
        ArgumentNullException.ThrowIfNull(reason);
        if (money <= Money.Zero(money.Currency))
        {
            throw new ArgumentOutOfRangeException(nameof(money), "The money of a hold is above zero.");
        }

        (Money, Reason) = (money, reason);
    }

    /// <summary>The money that is set aside.</summary>
    public Money Money { get; }

    /// <summary>The stated reason, which is the caller's text.</summary>
    public StatedReason Reason { get; }
}

/// <summary>The account freeze that an account had in place where it was kept before, as a load brings it (MG3 R14 and R17).</summary>
/// <param name="Blocks">What it blocks.</param>
/// <param name="Reason">The stated reason, which is the caller's text.</param>
public sealed record AccountFreezeToTakeOn(FreezeBlocks Blocks, StatedReason Reason);
