namespace MyBank.Legacy.Tooling;

/// <summary>
/// Everything the command reaches outside itself, so that a test can hand in its own: Docker, the network to
/// Fineract, the time, chance, the folder <c>legacy/</c>, the password store and the two outputs.
/// </summary>
public sealed record ToolingContext(
    IDocker Docker,
    HttpMessageHandler Network,
    TimeProvider Time,
    IRandomSource Random,
    string LegacyFolder,
    string StorePath,
    TextWriter Output,
    TextWriter Error);
