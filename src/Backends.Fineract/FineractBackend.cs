using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;

namespace MyBank.Backends.Fineract;

/// <summary>
/// The Fineract adapter: the reading side of the backend port over Fineract's API (CH9). It remembers nothing from one
/// call to the next (R5).
/// </summary>
public sealed class FineractBackend : IBackendBusinessDate, IDisposable
{
    /// <summary>The name of this backend, in the configuration and in every source reference (R1).</summary>
    public const string BackendName = "fineract";

    private readonly FineractClient _client;

    public FineractBackend(FineractSettings settings, TimeProvider time)
        : this(settings, time, FineractClient.Sockets(), FineractClient.DefaultLimit)
    {
    }

    internal FineractBackend(FineractSettings settings, TimeProvider time, HttpMessageHandler handler, TimeSpan limit) =>
        _client = new FineractClient(settings, handler, time, limit);

    /// <summary>Fineract's business date (R26). Never its COB date, and never a date of the calendar.</summary>
    public Task<BusinessDateAnswer> CurrentBusinessDate(CancellationToken cancellationToken) =>
        Task.FromResult<BusinessDateAnswer>(new BusinessDateAnswer.Unreachable("not built"));

    public void Dispose() => _client.Dispose();
}
