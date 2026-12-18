namespace MyBank.SchemaApplicator;

/// <summary>One batch of a script, and the line of the script on which it begins.</summary>
internal sealed record Batch(int Line, string Text);

/// <summary>Splits a script into batches at every line that holds only GO (SK2 R13).</summary>
internal static class Batches
{
    public static IReadOnlyList<Batch> Split(string text) => throw new NotImplementedException();
}
