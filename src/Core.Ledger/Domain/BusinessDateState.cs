namespace MyBank.Core.Ledger.Domain;

/// <summary>The state that a row of the history gives a business date (CL1 R8). The business date itself is open or closing.</summary>
public enum BusinessDateState
{
    Open,

    /// <summary>From the start of its close until the finish.</summary>
    Closing,

    /// <summary>In the past, and never opened again.</summary>
    Closed,
}
