using MyBank.Backends.Port.Domain;

namespace MyBank.Payments.Domain;

/// <summary>Why a return instruction is rejected with no backend asked (CH6 R15).</summary>
public enum NoReturn
{
    /// <summary>The entry is not the credit entry of an inward payment of the account.</summary>
    NoInwardPayment,

    /// <summary>The inward payment has gone back already.</summary>
    GoneBack,
}

/// <summary>The codes of ISO 20022's external code set for status reasons that the bank gives (CH4 R5, CH6 R4, CH10 R10), held once.</summary>
public static class RejectionReason
{
    /// <summary>The code of a reason for which a backend refuses a booking.</summary>
    public static string CodeOf(RefusalReason reason) => reason switch
    {
        RefusalReason.InsufficientFunds => "AM04",
        RefusalReason.AccountClosed => "AC04",
        RefusalReason.AccountBlocked => "AC06",
        RefusalReason.UnknownAccount => "AC01",
        RefusalReason.CurrencyDiffers => "AM03",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "The bank has no code for this reason."),
    };

    /// <summary>The code of a reason for which the bank itself refuses a return instruction.</summary>
    public static string CodeOf(NoReturn reason) => reason switch
    {
        NoReturn.NoInwardPayment => "AG09",
        NoReturn.GoneBack => "FF12",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "The bank has no code for this reason."),
    };
}
