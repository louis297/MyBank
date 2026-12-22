using MyBank.Backends.Port.Domain;

namespace MyBank.Payments.Domain;

/// <summary>The codes of ISO 20022's external code set for status reasons that the bank gives (CH4 R5), held once.</summary>
public static class RejectionReason
{
    /// <summary>The code of a reason for which a backend refuses a booking.</summary>
    public static string CodeOf(RefusalReason reason) => reason switch
    {
        RefusalReason.InsufficientFunds => "AM04",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "The bank has no code for this reason."),
    };
}
