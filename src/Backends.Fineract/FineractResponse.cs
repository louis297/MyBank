using System.Text.Json;

namespace MyBank.Backends.Fineract;

/// <summary>What Fineract sent back that the adapter can use (CH9 R8): an answer, or a refusal.</summary>
/// <param name="Read">The method and the path of the request, for a reason of the port.</param>
internal abstract record FineractResponse(string Read, int Status)
{
    /// <summary>A status from 200 to 299 with a JSON body.</summary>
    public sealed record Answer(string Read, int Status, JsonElement Body) : FineractResponse(Read, Status)
    {
        /// <summary>The answer lacks a member the adapter reads, or has it in another form.</summary>
        public UnreachableException Unusable(string what) => new($"{Read}: an unusable answer with the status {Status}: {what}");
    }

    /// <summary>A refusal: the status, its error code and the error codes of its entries.</summary>
    public sealed record Refusal(string Read, int Status, string Code, IReadOnlyList<string> EntryCodes) : FineractResponse(Read, Status)
    {
        public UnreachableException Unreachable() => new($"{Read}: refused with the status {Status}: {string.Join(", ", [Code, .. EntryCodes])}");
    }
}
