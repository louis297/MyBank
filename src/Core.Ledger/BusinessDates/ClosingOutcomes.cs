using MyBank.Primitives;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>What starting a close gave (CL1 R15).</summary>
public abstract record StartCloseOutcome
{
    private StartCloseOutcome()
    {
    }

    /// <summary>The business date is closing from now on.</summary>
    public sealed record Started : StartCloseOutcome;

    /// <summary>It was closing before.</summary>
    public sealed record AlreadyClosing : StartCloseOutcome;

    /// <summary>The date is before the business date.</summary>
    public sealed record AlreadyClosed : StartCloseOutcome;

    /// <summary>The date is after the business date, which is given.</summary>
    public sealed record NotTheBusinessDate(BusinessDate BusinessDate) : StartCloseOutcome;

    /// <summary>The core is on the real calendar, and the business date is not due.</summary>
    public sealed record NotDue : StartCloseOutcome;

    public sealed record NoBusinessDate : StartCloseOutcome;

    /// <summary>The store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : StartCloseOutcome;
}

/// <summary>What finishing a close gave (CL1 R16).</summary>
public abstract record FinishCloseOutcome
{
    private FinishCloseOutcome()
    {
    }

    /// <summary>The date is closed, and the one after it is the business date.</summary>
    public sealed record Closed(BusinessDate BusinessDate) : FinishCloseOutcome;

    /// <summary>The business date is open: nobody has started its close.</summary>
    public sealed record NotClosing : FinishCloseOutcome;

    /// <summary>The date is before the business date.</summary>
    public sealed record AlreadyClosed : FinishCloseOutcome;

    /// <summary>The date is after the business date, which is given.</summary>
    public sealed record NotTheBusinessDate(BusinessDate BusinessDate) : FinishCloseOutcome;

    public sealed record NoBusinessDate : FinishCloseOutcome;

    /// <summary>The store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : FinishCloseOutcome;
}
