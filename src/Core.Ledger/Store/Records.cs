using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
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

/// <summary>One row of <c>core.LedgerCurrency</c> (CL3 R7): a currency that the new core keeps its books in. Never changed.</summary>
public sealed class LedgerCurrencyRecord
{
    public required Currency Currency { get; set; }

    /// <summary>The business date on which it was added.</summary>
    public required BusinessDate KeptOn { get; set; }

    public required string KeptBy { get; set; }

    public required DateTimeOffset KeptAt { get; set; }
}

/// <summary>One row of <c>core.GlAccount</c> (CL3 R8). Never changed, its name included.</summary>
public sealed class GlAccountRecord
{
    /// <summary>The id that the database gives, and that posting lines hold. It is in no answer of the ledger.</summary>
    public int GlAccountId { get; set; }

    public required string GlAccountNumber { get; set; }

    public required string Name { get; set; }

    public required GlAccountType GlAccountType { get; set; }

    public required Currency Currency { get; set; }

    /// <summary>Whether accounts stand under it.</summary>
    public required bool HasSubledger { get; set; }

    /// <summary>The business date on which it was opened.</summary>
    public required BusinessDate OpenedOn { get; set; }

    public required string OpenedBy { get; set; }

    public required DateTimeOffset OpenedAt { get; set; }
}

/// <summary>One row of <c>core.Posting</c> (CL3 R17). Only the posting engine writes one, and it is never changed.</summary>
public sealed class PostingRecord
{
    /// <summary>The id that the database gives. It only grows, may have gaps, and orders nothing.</summary>
    public long PostingId { get; set; }

    public required string PostingReference { get; set; }

    public required PostingKind PostingKind { get; set; }

    public required BusinessDate BookingDate { get; set; }

    public required BusinessDate ValueDate { get; set; }

    public required DateTimeOffset RecordedAt { get; set; }

    public required string AskedBy { get; set; }

    public string? Narrative { get; set; }

    /// <summary>The posting that this one reverses, when it is a reversal.</summary>
    public long? ReversesPostingId { get; set; }
}

/// <summary>One row of <c>core.PostingLine</c> (CL3 R17). It is written with its posting, and never changed.</summary>
public sealed class PostingLineRecord
{
    private decimal _amount;

    public required long PostingId { get; set; }

    /// <summary>The place of the line in its posting, from 1.</summary>
    public required int Place { get; set; }

    public required int GlAccountId { get; set; }

    public required Side Side { get; set; }

    public required Currency Currency { get; set; }

    public required Money Amount
    {
        get => Money.Of(_amount, Currency);
        set => _amount = Columns.AmountOf(value, Currency);
    }

    /// <summary>What the GL account of the line says of a subledger. A foreign key holds it to that.</summary>
    public required bool HasSubledger { get; set; }

    /// <summary>The account that the line names, exactly when there is a subledger.</summary>
    public long? AccountId { get; set; }

    /// <summary>The line number among the lines of that account.</summary>
    public long? LineNumber { get; set; }
}

/// <summary>One row of <c>core.BatchBegun</c> (MG5 R9): that a load began to bring a package into the core. Written once, and never changed.</summary>
public sealed class BatchBegunRecord
{
    public required int BatchNumber { get; set; }

    /// <summary>The name of the package: the SHA-256 of its control file.</summary>
    public required string Package { get; set; }

    /// <summary>The day as at.</summary>
    public required BusinessDate AsAt { get; set; }

    /// <summary>The day after, which the database works out: the business date on which the batch was begun. No code writes it.</summary>
    public BusinessDate BegunOn { get; private set; }

    public required string BegunBy { get; set; }

    public required DateTimeOffset BegunAt { get; set; }
}

/// <summary>One row of <c>core.BatchEnded</c> (MG5 R9): that a load said that its batch is whole. Written once, and never changed.</summary>
public sealed class BatchEndedRecord
{
    public required int BatchNumber { get; set; }

    /// <summary>The business date on which it ended, which a foreign key keeps the one on which it was begun.</summary>
    public required BusinessDate EndedOn { get; set; }

    public required string EndedBy { get; set; }

    public required DateTimeOffset EndedAt { get; set; }
}
