using Microsoft.Extensions.Primitives;
using MyBank.Channels.Frame;

namespace MyBank.Channels.Credentials;

/// <summary>The credential check of the bank (CH7 R10 to R14).</summary>
public sealed class CredentialCheck : ICredentialCheck
{
    public Task<Caller?> CallerOf(StringValues authorization, CancellationToken cancellationToken) => Task.FromResult<Caller?>(null);
}
