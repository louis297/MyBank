namespace MyBank.Core.Ledger.Domain;

/// <summary>The state of a close request (CL1 R18). It changes once, and never goes back.</summary>
public enum CloseRequestState
{
    Requested,

    /// <summary>Its business date has closed.</summary>
    Done,

    /// <summary>EOD did not close its business date for it, and says why.</summary>
    Refused,
}

/// <summary>Why a close request was refused (CL1 R18).</summary>
public enum CloseRefusalReason
{
    /// <summary>The core is on the real calendar, and the business date was not due.</summary>
    NotDue,
}
