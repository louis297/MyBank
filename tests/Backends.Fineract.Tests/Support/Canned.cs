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

    public static byte[] Body(string name) =>
        File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Canned", name + ".json"));

    public static string Text(string name) => System.Text.Encoding.UTF8.GetString(Body(name));

    public static JsonNode Node(string name) => JsonNode.Parse(Body(name))!;

    public static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement;
}
