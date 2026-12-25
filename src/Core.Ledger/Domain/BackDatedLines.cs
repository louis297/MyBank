namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The back-dated lines of a business date that name one account, added up (PE6 R4): those whose posting was booked on that date and has an earlier
/// value date. They are the whole difference between a balance of the account on a past value date before that business date and after it.
/// </summary>
/// <param name="Account">The account.</param>
/// <param name="ByValueDate">One entry for each value date that such a line has, one or more, in ascending order.</param>
public sealed record BackDatedLines(AccountId Account, IReadOnlyList<ValueDateSums> ByValueDate);
