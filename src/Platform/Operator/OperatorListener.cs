using Microsoft.Extensions.Configuration;

namespace MyBank.Platform.Operator;

/// <summary>
/// The operator listener (CH2 R54, ADR 0007 points 10 to 14): <c>Operator:Url</c>, in the configuration of bank-api, is
/// one URL with the scheme http, a host, a port from 1 to 65535, and nothing after it. A request has arrived at the
/// operator listener when the local port of its connection is that port.
/// </summary>
public static class OperatorListener
{
    public const string UrlKey = "Operator:Url";

    /// <summary>Each problem with the setting, as one line that names the variable.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration) => throw new NotImplementedException();
}
