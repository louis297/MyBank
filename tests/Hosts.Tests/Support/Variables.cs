using Microsoft.Data.SqlClient;
using MyBank.FineractStandIn;
using MyBank.Testing;

namespace MyBank.Hosts.Tests.Support;

/// <summary>The environment of a host under test.</summary>
internal static class Variables
{
    public const string FineractPassword = "HostTestFineract1";

    /// <summary>The bank's time zone, which no host starts without (CL1 R33).</summary>
    public const string TimeZone = "Pacific/Auckland";

    private const string DatabasePassword = "NotARealPassword1";

    public static Dictionary<string, string> Of(TestDatabase database) => new()
    {
        ["ConnectionStrings__Core"] = database.Core,
        ["ConnectionStrings__Channels"] = database.Channels,
        ["ConnectionStrings__Payments"] = database.Payments,
        ["Bank__TimeZone"] = TimeZone,
    };

    /// <summary>Connection strings of a server that does not exist.</summary>
    public static Dictionary<string, string> Nowhere() => new()
    {
        ["ConnectionStrings__Core"] = At("mybank_core"),
        ["ConnectionStrings__Channels"] = At("mybank_channels"),
        ["ConnectionStrings__Payments"] = At("mybank_payments"),
        ["Bank__TimeZone"] = TimeZone,
    };

    /// <summary>The same with the backend Fineract at an address.</summary>
    public static Dictionary<string, string> WithFineract(this Dictionary<string, string> variables, string address)
    {
        variables["Backend__Name"] = "fineract";
        variables["Fineract__BaseUrl"] = address;
        variables["Fineract__Tenant"] = "default";
        variables["Fineract__User"] = "mifos";
        variables["Fineract__Password"] = FineractPassword;
        return variables;
    }

    public static Dictionary<string, string> WithFineract(this Dictionary<string, string> variables, StandIn standIn) =>
        variables.WithFineract(standIn.BaseAddress.AbsoluteUri);

    /// <summary>The same with the new core as the backend, and these settlement accounts (MG1 R5).</summary>
    public static Dictionary<string, string> WithTheNewCore(this Dictionary<string, string> variables, params (string Currency, string GlAccount)[] settlementAccounts)
    {
        variables["Backend__Name"] = "newcore";
        foreach (var (currency, glAccount) in settlementAccounts)
        {
            variables[$"NewCore__SettlementAccounts__{currency}"] = glAccount;
        }

        return variables;
    }

    /// <summary>A stand-in with the credential of <see cref="WithFineract(Dictionary{string, string}, string)"/> and the business date 2026-12-06.</summary>
    public static async Task<StandIn> StartStandIn()
    {
        var standIn = await StandIn.Start("default", "mifos", FineractPassword);
        standIn.BusinessDate = new DateOnly(2026, 12, 6);
        return standIn;
    }

    private static string At(string login) => new SqlConnectionStringBuilder
    {
        DataSource = "nowhere.invalid",
        InitialCatalog = "MyBank",
        UserID = login,
        Password = DatabasePassword,
        ConnectTimeout = 3,
        TrustServerCertificate = true,
    }.ConnectionString;
}
