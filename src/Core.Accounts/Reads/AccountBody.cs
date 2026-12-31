using System.Text.Json.Serialization;
using MyBank.Core.Accounts.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>An account on the wire (CL2 R16, CL7 R21, CL5 R22, PE1 R21, PE5 R17, MG3 R30), with no field that says nothing.</summary>
internal sealed record AccountBody(
    string Outcome,
    string AccountNumber,
    string AccountId,
    string CustomerNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProductCode,
    string Currency,
    string GlAccountNumber,
    string OpenedDate,
    string OpenedBy,
    string OpenedDateTime,
    string AccountState,
    string UnusedSinceDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DormancyDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AccountTakeOnBody? TakenOn,
    AmountBody Balance,
    AmountBody AmountOnHold,
    AmountBody AvailableBalance,
    long LastLineNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AccountFreezeBody? AccountFreeze)
{
    public static AccountBody Of(Account account, BusinessDate? dormancyDate) => new(
        "found",
        account.Number.Value,
        account.Id.ToString(),
        account.Customer.Value,
        account.Product?.Value,
        account.Currency.Code,
        account.GlAccount.Value,
        account.OpenedOn.ToString(),
        account.OpenedBy,
        InstantText.Of(account.OpenedAt),
        account.Balance.State.Word(),
        account.Balance.UnusedSince.ToString(),
        dormancyDate?.ToString(),
        account.TakenOn is { } takenOn ? AccountTakeOnBody.Of(takenOn) : null,
        AmountBody.Of(account.Balance.Kept),
        AmountBody.Of(account.Balance.OnHold),
        AmountBody.Of(account.Balance.Available),
        account.Balance.LastLineNumber,
        account.Freeze is { } freeze ? AccountFreezeBody.Of(freeze) : null);
}

/// <summary>The take-on record of an account, on the wire. Its date since which the account was unused never changes, and that of the account does.</summary>
internal sealed record AccountTakeOnBody(int BatchNumber, string AsAtDate, string FirstOpenedDate, string UnusedSinceDate)
{
    public static AccountTakeOnBody Of(AccountTakeOn takenOn) =>
        new(takenOn.Batch.Value, takenOn.AsAt.ToString(), takenOn.FirstOpenedOn.ToString(), takenOn.UnusedSince.ToString());
}

/// <summary>An account in the list of its customer, on the wire (CL2 R16, PE1 R21).</summary>
internal sealed record AccountOfCustomerBody(
    string AccountNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProductCode,
    string Currency,
    string OpenedDate)
{
    public static AccountOfCustomerBody Of(AccountOfCustomer account) =>
        new(account.Number.Value, account.Product?.Value, account.Currency.Code, account.OpenedOn.ToString());
}

/// <summary>An account freeze in place, on the wire.</summary>
internal sealed record AccountFreezeBody(string AccountFreezeId, string Blocks, string Reason, string PlacedDate, string PlacedBy, string PlacedDateTime)
{
    public static AccountFreezeBody Of(AccountFreeze freeze) =>
        new(freeze.Id.ToString(), freeze.Blocks.Word(), freeze.Reason.Value, freeze.PlacedOn.ToString(), freeze.PlacedBy, InstantText.Of(freeze.PlacedAt));
}
