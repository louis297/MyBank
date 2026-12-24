using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// One change of a business date's state, and the only one that may follow it (CL1 R8). So a date is opened, is closing and is
/// closed, in that order, and the next to open is the next calendar day: no date is skipped, and none comes back.
/// </summary>
public readonly record struct HistoryEntry(BusinessDate Date, BusinessDateState State)
{
    public HistoryEntry Next => throw new NotImplementedException();
}
