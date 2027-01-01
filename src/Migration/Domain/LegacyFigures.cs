using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>The legacy figures of a parallel run (MG8 R15), as the new core's side reads them.</summary>
/// <param name="Sha256">The SHA-256 of the file.</param>
/// <param name="Since">The day after which a payment is one of the run.</param>
/// <param name="AsAt">The day that the figures are as at.</param>
/// <param name="Accounts">What the legacy bank holds of each of its accounts.</param>
internal sealed record LegacyFigures(string Sha256, BusinessDate Since, BusinessDate AsAt, IReadOnlyDictionary<AccountNumber, LegacyAccount> Accounts);

/// <summary>An account of the legacy figures.</summary>
internal sealed record LegacyAccount(Currency Currency, LegacySide Side);
