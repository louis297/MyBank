using Microsoft.Extensions.Configuration;

namespace MyBank.ServiceDefaults;

/// <summary>
/// The setting that names the backend behind the port (CH9 R1): <c>Backend:Name</c>. The host says which names it can
/// compose. With no value, or an empty one, the host has no backend.
/// </summary>
public static class BackendSetting
{
    public const string Key = "Backend:Name";

    /// <summary>The name of the backend, or null when the configuration names none, or one the host does not know.</summary>
    public static string? Name(IConfiguration configuration, params IReadOnlyList<string> known) =>
        configuration[Key] is { Length: > 0 } name && known.Contains(name, StringComparer.Ordinal) ? name : null;

    /// <summary>The problem with the setting, if there is one, as one line that names the variable.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration, params IReadOnlyList<string> known) =>
        configuration[Key] is { Length: > 0 } name && !known.Contains(name, StringComparer.Ordinal)
            ? [$"{Key.Replace(":", "__", StringComparison.Ordinal)}: the bank has no backend of that name. It is one of: {string.Join(", ", known)}; or none."]
            : [];
}
