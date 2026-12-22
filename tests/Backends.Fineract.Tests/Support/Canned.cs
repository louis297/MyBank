using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Backends.Fineract.Tests.Support;

/// <summary>The bodies of Fineract's responses, kept under Canned/ byte for byte (CH9 R30).</summary>
internal static class Canned
{
    public const string BusinessDate = "baseline/businessdate";
    public const string Account = "baseline/savingsaccounts_external-id_99-0001-0000002-000";
    public const string UnknownAccount = "baseline/savingsaccounts_external-id_99-0001-0099999-000.404";
    public const string Product = "baseline/savingsproducts_3";
    public const string WrongPassword = "baseline/businessdate_wrong-password.401";
    public const string UnknownTenant = "baseline/businessdate_unknown-tenant.400";

    // The canned responses of a booking (CH4 R50), and the references they were taken under.
    public const string PaymentTypes = "baseline/paymenttypes";
    public const string WithdrawnReference = "MB-e3574a3a1409d9c928dce2a6fd8da81c";
    public const string UndoneReference = "MB-253a1385230d0966d9272e0dfcaf9555";
    public const string Withdrawn = Look + WithdrawnReference;
    public const string Undone = Look + UndoneReference;
    public const string NoSuchReference = Look + "MB-aaaa643cd801c69f3bef2f7fa0579539.404";
    public const string Withdrawal = Write + "withdrawal";
    public const string Deposit = Write + "deposit";
    public const string LackOfMoney = Write + "withdrawal_lack-of-money.403";
    public const string ExternalIdInUse = Write + "withdrawal_external-id-in-use.403";
    public const string Conflict = Write + "deposit_conflict.409";

    private const string Look = "bookings/savingsaccounts_external-id_99-0001-0000002-000_transactions_external-id_";
    private const string Write = "bookings/POST_savingsaccounts_external-id_99-0001-0000002-000_transactions_command=";

    public static byte[] Body(string name) =>
        File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Canned", name + ".json"));

    public static string Text(string name) => System.Text.Encoding.UTF8.GetString(Body(name));

    public static JsonNode Node(string name) => JsonNode.Parse(Body(name))!;

    public static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement;
}
