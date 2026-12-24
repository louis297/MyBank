using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>What an account is to a posting (CL7 R12 and R14, CL4 R9). None of it ever changes.</summary>
/// <param name="Id">The account id, by which a posting line names the account.</param>
/// <param name="Number">Its account number.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="GlAccount">The GL account that it stands under, which every line that names it is against.</param>
/// <param name="OpenedOn">Its opening date. It had no day before that one.</param>
public sealed record PostingAccount(AccountId Id, AccountNumber Number, Currency Currency, GlAccountNumber GlAccount, BusinessDate OpenedOn);

/// <summary>An account that an account posting names, as it was found under its lock.</summary>
/// <param name="Account">What it is to a posting.</param>
/// <param name="Balance">Its balance.</param>
public sealed record FoundAccount(PostingAccount Account, AccountBalance Balance);
