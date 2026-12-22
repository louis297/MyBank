using System.Text.Json;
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
    public async Task<BusinessDateAnswer> CurrentBusinessDate(CancellationToken cancellationToken)
    {
        try
        {
            var answer = await Answer("/businessdate", string.Empty, cancellationToken);
            if (answer.Body.ValueKind != JsonValueKind.Array)
            {
                throw answer.Unusable("it is no list of dates");
            }

            foreach (var entry in answer.Body.EnumerateArray())
            {
                if (Wire.Text(entry, "type") == "BUSINESS_DATE")
                {
                    return Wire.Member(entry, "date") is { } member && Wire.TryDate(member, out var date)
                        ? new BusinessDateAnswer.Found(date.Value)
                        : throw answer.Unusable("the business date has no date that can be read");
                }
            }

            throw new UnreachableException($"{answer.Read}: Fineract has no business date");
        }
        catch (UnreachableException unreachable)
        {
            return new BusinessDateAnswer.Unreachable(unreachable.Message);
        }
    }

    /// <summary>The answer to a read whose refusal has no meaning of its own: any refusal is unreachable (R24).</summary>
    private async Task<FineractResponse.Answer> Answer(string path, string query, CancellationToken cancellationToken) =>
        await _client.Get(path, query, cancellationToken) switch
        {
            FineractResponse.Answer answer => answer,
            FineractResponse.Refusal refusal => throw refusal.Unreachable(),
            var other => throw new InvalidOperationException($"The client gave a response of the kind {other.GetType().Name}."),
        };

    public void Dispose() => _client.Dispose();
}
