namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The sums of one account up to a value date, and those of each later value date (PE6 R5). So the sums up to any day after that value date are the first
/// with those of the value dates up to the day.
/// </summary>
/// <param name="Account">The account.</param>
/// <param name="UpToTheDate">The sums of its lines that count from the value date or before. Both are zero when there are none.</param>
/// <param name="Later">One entry for each later value date that a line of the account has, in ascending order.</param>
public sealed record AccountSumsByValueDate(AccountId Account, AccountSums UpToTheDate, IReadOnlyList<ValueDateSums> Later);
