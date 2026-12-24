using System.Text.Json.Serialization;
using MyBank.Core.Accounts.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Reads;

/// <summary>An account on the wire (CL2 R16, CL7 R21, CL5 R22), with no field that says nothing.</summary>
internal sealed record AccountBody(
    string Outcome,
    string AccountNumber,
    string AccountId,
    string CustomerNumber,
    string Currency,
    string GlAccountNumber,
    string OpenedDate,
    string OpenedBy,
    string OpenedDateTime,
    string AccountState,
    AmountBody Balance,
    AmountBody AmountOnHold,
    AmountBody AvailableBalance,
    long LastLineNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AccountFreezeBody? AccountFreeze)
{
    public static AccountBody Of(Account account) => new(
        "found",
        account.Number.Value,
        account.Id.ToString(),
        account.Content.Customer.Value,
        account.Content.Currency.Code,
        account.Content.GlAccount.Value,
        account.OpenedOn.ToString(),
        account.OpenedBy,
        InstantText.Of(account.OpenedAt),
        account.Balance.State.Word(),
        AmountBody.Of(account.Balance.Kept),
        AmountBody.Of(account.Balance.OnHold),
        AmountBody.Of(account.Balance.Available),
        account.Balance.LastLineNumber,
        account.Freeze is { } freeze ? AccountFreezeBody.Of(freeze) : null);
}

/// <summary>An account freeze in place, on the wire.</summary>
internal sealed record AccountFreezeBody(string AccountFreezeId, string Blocks, string Reason, string PlacedDate, string PlacedBy, string PlacedDateTime)
{
    public static AccountFreezeBody Of(AccountFreeze freeze) =>
        new(freeze.Id.ToString(), freeze.Blocks.Word(), freeze.Reason.Value, freeze.PlacedOn.ToString(), freeze.PlacedBy, InstantText.Of(freeze.PlacedAt));
}
