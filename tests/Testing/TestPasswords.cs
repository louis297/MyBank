using MyBank.SchemaApplicator;

namespace MyBank.Testing;

/// <summary>
/// The passwords of the four logins on a test server, worked out from the administrator's password (SK2 R25,
/// ADR 0002 point 29), so that every run on one server uses the same four and none is stored.
/// </summary>
public static class TestPasswords
{
    public static LoginPasswords For(string administratorPassword) => throw new NotImplementedException();
}
