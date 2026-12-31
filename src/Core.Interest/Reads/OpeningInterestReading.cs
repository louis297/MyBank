using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Reads;

/// <summary>The opening accrued interest of an account (MG5 R24).</summary>
/// <param name="Amount">What it had earned and had not been paid, as it was brought.</param>
/// <param name="Money">What that rounds to, half away from zero: the money that the taking on posted for it.</param>
/// <param name="AsAt">The day as at.</param>
public sealed record OpeningInterestOfAnAccount(UnroundedAmount Amount, Money Money, BusinessDate AsAt);

/// <summary>
/// The read of the opening accrued interest of many accounts (MG5 R24). It takes no lock and changes nothing, and is answered whatever the state of the business
/// date. The record names no batch, so the caller names the accounts.
/// </summary>
public sealed class OpeningInterestReading(ModuleTransactions transactions)
{
    /// <summary>How many accounts a list has at most.</summary>
    public const int LargestList = 1_000;

    /// <summary>The opening accrued interest of each of these accounts that has one.</summary>
    /// <param name="accounts">The accounts, 1 to 1,000.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<IReadOnlyDictionary<AccountId, OpeningInterestOfAnAccount>> Read(IReadOnlyCollection<AccountId> accounts, CancellationToken cancellationToken) =>
        transactions.Picture((picture, token) => Read(picture, accounts, token), cancellationToken);

    /// <summary>The same, in a picture that the caller made.</summary>
    public Task<IReadOnlyDictionary<AccountId, OpeningInterestOfAnAccount>> Read(
        ModuleTransaction picture, IReadOnlyCollection<AccountId> accounts, CancellationToken cancellationToken) => throw new NotImplementedException();
}
