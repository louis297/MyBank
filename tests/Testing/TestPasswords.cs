using System.Security.Cryptography;
using System.Text;
using MyBank.SchemaApplicator;

namespace MyBank.Testing;

/// <summary>
/// The passwords of the four logins on a test server, worked out from the administrator's password (SK2 R25,
/// ADR 0002 point 29), so that every run on one server uses the same four and none is stored.
/// </summary>
public static class TestPasswords
{
    /// <summary>
    /// For each login, an HMAC-SHA256 of its real name keyed with the administrator's password, written in hex
    /// after a prefix that gives the upper case letter, the digit and the symbol SQL Server's policy asks for.
    /// </summary>
    public static LoginPasswords For(string administratorPassword)
    {
        var key = Encoding.UTF8.GetBytes(administratorPassword);
        string Derive(string login) =>
            "Tp1!" + Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(login))).ToLowerInvariant();

        var real = Logins.Real;
        return new LoginPasswords(Derive(real.Owner), Derive(real.Core), Derive(real.Channels), Derive(real.Payments));
    }
}
