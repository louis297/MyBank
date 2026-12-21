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

    public static SourceReference Of(string? backend, string? id) => throw new NotImplementedException();

    public static bool TryOf(string? backend, string? id, [NotNullWhen(true)] out SourceReference? reference) => throw new NotImplementedException();

    public override string ToString() => $"{Backend}:{Id}";
}
