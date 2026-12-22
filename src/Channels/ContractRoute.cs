using MyBank.Channels.Frame;

namespace MyBank.Channels;

/// <summary>
/// What a route of the outward contract is given (CH3 R13): the name of the credential that the request presented, the
/// values of the path's parameters, the query parameters that the request has, each decoded, and the services of the
/// host, through which it reaches its use case.
/// </summary>
public sealed record ContractRequest(
    string CredentialName,
    IReadOnlyDictionary<string, string> Values,
    IReadOnlyDictionary<string, string> Query,
    IServiceProvider Services);

/// <summary>What a route of the outward contract gives back (CH3 R13): a result or an error. The frame writes either.</summary>
public abstract record ContractAnswer
{
    private ContractAnswer()
    {
    }

    /// <summary>A result, written with the status 200 as JSON (CH1 R23).</summary>
    public sealed record Result(object Body) : ContractAnswer;

    /// <summary>An error (CH1 R18), with the status of its kind, and a detail or none.</summary>
    public sealed record Error(ErrorKind Kind, string? Detail = null) : ContractAnswer;
}

/// <summary>
/// A route of the outward contract: its method (GET or POST), its path as the description writes it
/// (/v1/accounts/{accountNumber}/entries), the names of its query parameters, and what answers it. A route does not write
/// a response itself.
/// </summary>
public sealed record ContractRoute(
    string Method,
    string Path,
    IReadOnlyList<string> QueryParameters,
    Func<ContractRequest, CancellationToken, Task<ContractAnswer>> Answer);
