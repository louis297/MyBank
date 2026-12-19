using System.Text.Json;

namespace MyBank.Legacy.Tooling;

/// <summary>How a call to Fineract that did not end in an answer or a refusal failed (LG1 R16).</summary>
public enum FailureKind
{
    /// <summary>Fineract answered <c>401</c>: it did not accept the credential.</summary>
    CredentialRefused,

    /// <summary>A response that is neither an answer, nor a refusal, nor a refused credential.</summary>
    Unexpected,

    /// <summary>No response, or none within the time limit.</summary>
    Unreachable,
}

/// <summary>
/// What a call to Fineract gives back when it does not fail (LG1 R17): an <see cref="Answer"/> or a
/// <see cref="Refusal"/>.
/// </summary>
public abstract record FineractResult;

/// <summary>Fineract did what was asked. <see cref="Body"/> is the body, as JSON, untouched.</summary>
public sealed record Answer(JsonElement Body) : FineractResult;

/// <summary>
/// Fineract understood the request and will not carry it out. The caller decides what it means, by its error
/// codes. <see cref="Message"/> and each entry's message are Fineract's texts for a person, null for a request
/// that holds a password.
/// </summary>
public sealed record Refusal(int Status, string Code, IReadOnlyList<RefusalEntry> Entries, string? Message) : FineractResult
{
    public override string ToString() =>
        $"Fineract refused ({Status}): {Code}" + string.Concat(Entries.Select(entry => $"; {entry.Code} ({entry.ParameterName})"));
}

/// <summary>One entry of a refusal's <c>errors</c>: its error code and the parameter it is about.</summary>
public sealed record RefusalEntry(string Code, string? ParameterName, string? Message);

/// <summary>
/// A call to Fineract that failed (LG1 R16, R17). It carries the kind, the method and path of the request and,
/// for the kind unexpected, the status. It holds no request body, no credential and no value Fineract repeated.
/// </summary>
public sealed class FineractFailure(FailureKind kind, string method, string path, int? status, Exception? inner = null)
    : ToolingException(Describe(kind, method, path, status), inner)
{
    public FailureKind Kind { get; } = kind;

    public string Method { get; } = method;

    public string RequestPath { get; } = path;

    public int? Status { get; } = status;

    private static string Describe(FailureKind kind, string method, string path, int? status) => kind switch
    {
        FailureKind.CredentialRefused => $"{method} {path}: Fineract did not accept the credential (401).",
        FailureKind.Unexpected => $"{method} {path}: Fineract gave a response that is neither an answer nor a refusal ({status}).",
        _ => $"{method} {path}: Fineract could not be reached, or did not answer in time.",
    };
}
