namespace MyBank.Architecture.Tests;

/// <summary>One row of the table in ADR 0001 point 5: a project under src/ and what it may reference.</summary>
public sealed record ModuleRow(string ShortName, IReadOnlyList<string> MayReference);

/// <summary>
/// The table of ADR 0001 point 5, written out as data, all nineteen rows. A project that does not exist yet
/// is here all the same. A change to the table is made in ADR 0001 and here in the same change.
/// </summary>
public static class ModuleTable
{
    /// <summary>"Any project above the hosts": the twelve rows above BankApi.</summary>
    public static IReadOnlyList<string> AboveTheHosts { get; } =
    [
        "Primitives", "Platform", "Core.Ledger", "Core.Products", "Core.Accounts", "Core.Interest", "Core.Eod", "Backends.Port",
        "Backends.Fineract", "Backends.NewCore", "Payments", "Channels",
    ];

    private static readonly string[] ForAHost = [.. AboveTheHosts, "ServiceDefaults", "SchemaApplicator"];

    public static IReadOnlyList<ModuleRow> Rows { get; } =
    [
        new("Primitives", []),
        new("Platform", ["Primitives"]),
        new("Core.Ledger", ["Primitives", "Platform"]),
        new("Core.Products", ["Core.Ledger", "Primitives", "Platform"]),
        new("Core.Accounts", ["Core.Ledger", "Core.Products", "Primitives", "Platform"]),
        new("Core.Interest", ["Core.Accounts", "Core.Products", "Core.Ledger", "Primitives", "Platform"]),
        new("Core.Eod", ["Core.Interest", "Core.Accounts", "Core.Products", "Core.Ledger", "Primitives", "Platform"]),
        new("Backends.Port", ["Primitives"]),
        new("Backends.Fineract", ["Backends.Port", "Primitives"]),
        new("Backends.NewCore", ["Backends.Port", "Core.Accounts", "Core.Ledger", "Primitives"]),
        new("Payments", ["Backends.Port", "Primitives", "Platform"]),
        new("Channels", ["Payments", "Backends.Port", "Primitives", "Platform"]),
        new("BankApi", ForAHost),
        new("BankWorker", ForAHost),
        new("Migration", [.. ForAHost, "Migration.Extract"]),
        new("Migration.Extract", ["Primitives"]),
        new("SchemaApplicator", []),
        new("ServiceDefaults", []),
        new("AppHost", []),
    ];

    /// <summary>The only projects in which an Aspire package or SDK may appear (ADR 0001 point 43).</summary>
    public static IReadOnlyList<string> MayUseAspire { get; } = ["AppHost", "ServiceDefaults"];

    /// <summary>The projects that declare no package at all (ADR 0001 point 11).</summary>
    public static IReadOnlyList<string> DeclareNoPackage { get; } = ["Primitives"];

    public static ModuleRow? Find(string shortName) =>
        Rows.FirstOrDefault(row => string.Equals(row.ShortName, shortName, StringComparison.Ordinal));
}
