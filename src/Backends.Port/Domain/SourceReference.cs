using System.Diagnostics.CodeAnalysis;

namespace MyBank.Backends.Port.Domain;

/// <summary>
/// Which piece of a backend's activity an item is (CH2 R19): the backend's name, 1 to 20 lower-case letters and
/// digits, and the backend's own id, 1 to 100 characters, each a letter, a digit or one of <c>- . _ :</c>. Both parts
/// are matched exactly.
/// </summary>
public sealed record SourceReference
{
    public const int MaxBackendLength = 20;
    public const int MaxIdLength = 100;

    private SourceReference(string backend, string id)
    {
        Backend = backend;
        Id = id;
    }

    public string Backend { get; }

    public string Id { get; }

    public static SourceReference Of(string? backend, string? id) =>
        TryOf(backend, id, out var reference)
            ? reference
            : throw new ArgumentException(
                $"A source reference is a backend's name of 1 to {MaxBackendLength} lower-case letters and digits, and an id of 1 to {MaxIdLength} letters, digits and - . _ :.");

    public static bool TryOf(string? backend, string? id, [NotNullWhen(true)] out SourceReference? reference)
    {
        reference = IsBackend(backend) && IsId(id) ? new SourceReference(backend, id) : null;
        return reference is not null;
    }

    /// <summary>Whether the text is a backend's name in its form.</summary>
    public static bool IsBackend([NotNullWhen(true)] string? backend) =>
        backend is { Length: >= 1 and <= MaxBackendLength } && backend.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c));

    private static bool IsId([NotNullWhen(true)] string? id) =>
        id is { Length: >= 1 and <= MaxIdLength } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or ':');

    public override string ToString() => $"{Backend}:{Id}";
}
