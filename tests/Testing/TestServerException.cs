namespace MyBank.Testing;

/// <summary>A test server could not be had. The message never holds a password or a connection string.</summary>
public sealed class TestServerException(string message) : Exception(message);
