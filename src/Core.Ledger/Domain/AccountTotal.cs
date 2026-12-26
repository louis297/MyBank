using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The lines that name an account against one GL account, added up (CL6 R6, PE5 R7). What a credit means to the account is not the ledger's to know,
/// so there is no balance here.
/// </summary>
/// <param name="Account">The account.</param>
/// <param name="GlAccount">The GL account that the lines are against. By code it is one for an account.</param>
/// <param name="Debits">The sum of the debit lines, in the currency of the GL account.</param>
/// <param name="Credits">The sum of the credit lines.</param>
/// <param name="Lines">The number of the lines, one or more.</param>
/// <param name="LastLineNumber">The highest of their line numbers.</param>
/// <param name="LastMovementOn">
/// The latest booking date among the lines whose posting is a movement and reverses none, or null when none is of such a posting. What the date is for is
/// not the ledger's to know.
/// </param>
public sealed record AccountTotal(
    AccountId Account, GlAccountNumber GlAccount, Money Debits, Money Credits, long Lines, LineNumber LastLineNumber, BusinessDate? LastMovementOn);
