using System.Diagnostics.CodeAnalysis;

namespace MyBank.Backends.Port.Domain;

/// <summary>Where a page of activity ends, as the adapter wrote it: text of 1 to 200 characters (CH2 R18).</summary>
public sealed record IntakePosition
{
    public const int MaxLength = 200;

    private IntakePosition(string text) => Text = text;

    public string Text { get; }

    public static IntakePosition Of(string? text) => throw new NotImplementedException();

    public static bool TryOf(string? text, [NotNullWhen(true)] out IntakePosition? position) => throw new NotImplementedException();

    public override string ToString() => Text;
}
