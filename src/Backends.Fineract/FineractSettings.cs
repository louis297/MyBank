namespace MyBank.Backends.Fineract;

/// <summary>
/// Where Fineract is, and as whom the adapter reads it (CH9 R2). A class and not a record: nothing here writes the
/// password (R3).
/// </summary>
public sealed class FineractSettings
{
    internal FineractSettings(Uri baseAddress, string tenant, string user, string password)
    {
        BaseAddress = baseAddress;
        Tenant = tenant;
        User = user;
        Password = password;
    }

    /// <summary>The base address of Fineract's API. It is not a secret, and may be logged (R3).</summary>
    public Uri BaseAddress { get; }

    internal string Tenant { get; }

    internal string User { get; }

    internal string Password { get; }
}
