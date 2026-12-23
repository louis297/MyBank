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

    // The refusals of CH10 R9, and the bookings they were taken for.
    public const string UnknownNumber = "99-0001-0099999-000";
    public const string ClosedNumber = "99-0001-0000045-001";
    public const string NoSuchAccountToTheLook = "bookings/savingsaccounts_external-id_" + UnknownNumber + "_transactions_external-id_MB-aaaa643cd801c69f3bef2f7fa0579539.404";

    /// <summary>The refusal of a write to an account that is not there, is closed, or is blocked in one of three ways.</summary>
    public static string RefusedWrite(string command, string how) => how switch
    {
        "unknown-account" => $"bookings/POST_savingsaccounts_external-id_{UnknownNumber}_transactions_command={command}_{how}.404",
        "closed" => $"bookings/POST_savingsaccounts_external-id_{ClosedNumber}_transactions_command={command}_{how}.400",
        _ => $"{Write}{command}_{how}.403",
    };

    private const string Look = "bookings/savingsaccounts_external-id_99-0001-0000002-000_transactions_external-id_";
    private const string Write = "bookings/POST_savingsaccounts_external-id_99-0001-0000002-000_transactions_command=";

    public static byte[] Body(string name) =>
        File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Canned", name + ".json"));

    public static string Text(string name) => System.Text.Encoding.UTF8.GetString(Body(name));

    public static JsonNode Node(string name) => JsonNode.Parse(Body(name))!;

    public static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement;
}
