using Microsoft.Extensions.Primitives;
using MyBank.Channels.Frame;

namespace MyBank.Channels.Tests.Support;

/// <summary>
/// The answer of a test to "who is the caller" (CH7 R36): a secret that the test names is good, and has the caller that the
/// test names. Every other is not. It opens no database.
/// </summary>
internal sealed class CredentialsOfTest(params (string CorporateCustomerId, string Secret)[] credentials) : ICredentialCheck
{
    /// <summary>The credential id of every caller.</summary>
    public const string CredentialId = "0123456789abcdef0123456789abcdef";

    public Task<Caller?> CallerOf(StringValues authorization, CancellationToken cancellationToken) => Task.FromResult(
        credentials.Where(credential => authorization == $"Bearer {credential.Secret}").Select(credential => new Caller(credential.CorporateCustomerId, CredentialId)).SingleOrDefault());
}
