namespace MyBank.Legacy.Tooling;

/// <summary>
/// Something the tooling could not do. Its message is for a person and holds no password (LG1 R14).
/// </summary>
public class ToolingException(string message, Exception? inner = null) : Exception(message, inner);
