using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;

namespace MyBank.Platform.Operator;

/// <summary>
/// The operator listener (CH2 R54, ADR 0007 points 10 to 14): <c>Operator:Url</c>, in the configuration of bank-api, is
/// one URL with the scheme http, a host, a port from 1 to 65535, and nothing after it. A request has arrived at the
/// operator listener when the local port of its connection is that port.
/// </summary>
public static partial class OperatorListener
{
    public const string UrlKey = "Operator:Url";

    private const string ContractUrlsKey = "ASPNETCORE_URLS";

    private static readonly string Variable = UrlKey.Replace(":", "__", StringComparison.Ordinal);

    /// <summary>Each problem with the setting, as one line that names the variable.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration)
    {
        if (configuration[UrlKey] is not { } url)
        {
            return [];
        }

        if (PortOf(url) is not { } port)
        {
            return [$"{Variable}: the operator listener is one URL, http://, a host and a port from 1 to 65535, with nothing after it."];
        }

        return ContractPorts(configuration).Contains(port)
            ? [$"{Variable}: the port {port} of the operator listener is also a port of ASPNETCORE_URLS, where the outward contract is served."]
            : [];
    }

    /// <summary>The URL of the operator listener, or null when the configuration gives none.</summary>
    public static string? Url(IConfiguration configuration) => configuration[UrlKey];

    /// <summary>The port of the operator listener, or null when the configuration gives none.</summary>
    public static int? Port(IConfiguration configuration) => configuration[UrlKey] is { } url ? PortOf(url) : null;

    private static int? PortOf(string url)
    {
        var match = Form().Match(url);
        return match.Success && int.TryParse(match.Groups["port"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is >= 1 and <= 65535
            ? port
            : null;
    }

    /// <summary>The ports of the addresses of ASPNETCORE_URLS.</summary>
    private static HashSet<int> ContractPorts(IConfiguration configuration) =>
    [
        .. (configuration[ContractUrlsKey] ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(address => AnyPort().Match(address))
            .Where(match => match.Success)
            .Select(match => int.Parse(match.Groups["port"].Value, CultureInfo.InvariantCulture)),
    ];

    [GeneratedRegex(@"^http://(?<host>\[[0-9A-Fa-f:.]+\]|[A-Za-z0-9.\-]+):(?<port>[0-9]{1,5})$")]
    private static partial Regex Form();

    [GeneratedRegex(@"^[A-Za-z]+://[^/]*:(?<port>[0-9]{1,5})(/.*)?$")]
    private static partial Regex AnyPort();
}
