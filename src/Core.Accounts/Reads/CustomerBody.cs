using System.Text.Json.Serialization;
using MyBank.Core.Accounts.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Reads;

/// <summary>A customer on the wire (CL2 R16, MG3 R30), with no field that says nothing.</summary>
internal sealed record CustomerBody(
    string Outcome,
    string CustomerNumber,
    string CustomerKind,
    string Name,
    string OpenedDate,
    string OpenedBy,
    string OpenedDateTime,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TakenOnBatchNumber,
    IEnumerable<AccountOfCustomerBody> Accounts)
{
    public static CustomerBody Of(Customer customer) => new(
        "found",
        customer.Number.Value,
        customer.Content.Kind.Word(),
        customer.Content.Name.Value,
        customer.OpenedOn.ToString(),
        customer.OpenedBy,
        InstantText.Of(customer.OpenedAt),
        customer.TakenOnBatch?.Value,
        customer.Accounts.Select(AccountOfCustomerBody.Of));
}
