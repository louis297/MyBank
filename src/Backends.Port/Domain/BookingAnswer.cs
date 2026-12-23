namespace MyBank.Backends.Port.Domain;

/// <summary>The answer to a booking that was asked for (CH4 R32): booked, refused, or try again later.</summary>
public abstract record BookingAnswer
{
    private BookingAnswer()
    {
    }

    /// <summary>The backend holds one movement for the booking reference, made by this call or by an earlier one.</summary>
    public sealed record Booked : BookingAnswer;

    /// <summary>The backend will not make the booking, for a reason of the bank's business, and holds nothing for it.</summary>
    public sealed record Refused(RefusalReason Reason) : BookingAnswer;

    /// <summary>
    /// The backend gave no answer that can be used now, and the reason, as text for a log entry. Whether the booking was
    /// made is not known, and the same booking may be asked for again under the same booking reference.
    /// </summary>
    public sealed record TryAgainLater(string Reason) : BookingAnswer;
}

/// <summary>Why a backend will not make a booking (CH4 R32, CH10 R5). All but the first are for a debit and for a credit.</summary>
public enum RefusalReason
{
    /// <summary>The account does not hold the money, for a debit alone.</summary>
    InsufficientFunds,

    /// <summary>The backend has the account, and takes no booking on it any more.</summary>
    AccountClosed,

    /// <summary>The backend has the account, and takes no booking of this direction on it now.</summary>
    AccountBlocked,

    /// <summary>The backend has no account with this number.</summary>
    UnknownAccount,

    /// <summary>The backend keeps the account in another currency than the amount's.</summary>
    CurrencyDiffers,
}
