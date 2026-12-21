using Microsoft.AspNetCore.Http;

namespace MyBank.Channels;

/// <summary>
/// A route of the outward contract: its method (GET or POST), its path as the description writes it
/// (/v1/accounts/{accountNumber}/entries), and what answers it. The answer is the result, which the frame writes
/// with the status 200 as JSON (CH1 R23). The values of the path's parameters are in the request's route values.
/// </summary>
public sealed record ContractRoute(string Method, string Path, Func<HttpContext, Task<object>> Answer);
