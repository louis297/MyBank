using MyBank.Channels.Frame;

namespace MyBank.Channels;

/// <summary>
/// What a route of the outward contract is given (CH3 R13): the corporate customer id of the caller, the values of the
/// path's parameters, the query parameters that the request has, each decoded, the strings of its body as they were sent,
/// each by its path, such as payee.account (CH4 R9), and the services of the host, through which it reaches its use case.
/// </summary>
public sealed record ContractRequest(
    string CorporateCustomerId,
    IReadOnlyDictionary<string, string> Values,
    IReadOnlyDictionary<string, string> Query,
    IReadOnlyDictionary<string, string> Body,
    IServiceProvider Services);

/// <summary>
/// What a route of the outward contract gives back (CH3 R13, CH8 R22): a result, a document or an error. The frame writes
/// each.
/// </summary>
public abstract record ContractAnswer
{
    private ContractAnswer()
    {
    }

    /// <summary>A result, written with the status 200 as JSON (CH1 R23).</summary>
    public sealed record Result(object Body) : ContractAnswer;

    /// <summary>
    /// A result that is a document (CH8 R22): its media type and the bytes of its whole body, written with the status 200
    /// as they are.
    /// </summary>
    public sealed record Document(string MediaType, ReadOnlyMemory<byte> Body) : ContractAnswer;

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
    Func<ContractRequest, CancellationToken, Task<ContractAnswer>> Answer)
{
    /// <summary>The fields of the body of a POST (CH4 R9). The body of a GET is not read.</summary>
    public IReadOnlyList<BodyField> Body { get; init; } = [];
}
