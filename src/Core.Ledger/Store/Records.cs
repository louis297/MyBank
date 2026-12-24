using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Store;

/// <summary>The one row of <c>core.FirstBusinessDate</c> (CL1 R8): written once, and never changed.</summary>
public sealed class FirstBusinessDateRecord
{
    /// <summary>The key, which holds the table to one row.</summary>
    public byte OneRow { get; set; } = 1;

    public required BusinessDate BusinessDate { get; set; }

    public required CalendarMode CalendarMode { get; set; }

    public required string SetBy { get; set; }

    public required DateTimeOffset SetAt { get; set; }
}

/// <summary>One row of <c>core.BusinessDateChange</c>, the history (CL1 R8): a change of a business date's state. Never changed.</summary>
public sealed class BusinessDateChangeRecord
{
    public required BusinessDate BusinessDate { get; set; }

    public required BusinessDateState State { get; set; }

    /// <summary>The system time of the change. It decides no order.</summary>
    public required DateTimeOffset ChangedAt { get; set; }
}

/// <summary>One row of <c>core.BusinessDateCloseRequest</c> (CL1 R18): what an operator asked, and what became of it.</summary>
public sealed class CloseRequestRecord
{
    public required BusinessDate BusinessDate { get; set; }

    public required string RequestedBy { get; set; }

    public required DateTimeOffset RequestedAt { get; set; }

    public required CloseRequestState State { get; set; }

    /// <summary>There exactly when the request is refused.</summary>
    public CloseRefusalReason? RefusalReason { get; set; }

    /// <summary>Absent exactly while the request is requested.</summary>
    public DateTimeOffset? EndedAt { get; set; }
}
