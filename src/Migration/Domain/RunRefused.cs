namespace MyBank.Migration.Domain;

/// <summary>
/// MG8 R16, R19 and R23: what a parallel run is refused for, or stopped by. The message is for a person and says the whole. It holds no name of a customer, no tax
/// number and no stated reason.
/// </summary>
internal sealed class RunRefused(string message) : Exception(message);
