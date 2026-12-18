namespace MyBank.SchemaApplicator;

/// <summary>
/// The names of the four logins (SK2, "Words used below"): the owner login and the three module logins.
/// The command always uses <see cref="Real"/>; a test may run provisioning, applying and reset under names of
/// its own.
/// </summary>
public sealed record Logins(string Owner, string Core, string Channels, string Payments)
{
    /// <summary>The real names, written here once (ADR 0002 point 9).</summary>
    public static Logins Real { get; } = new("mybank_owner", "mybank_core", "mybank_channels", "mybank_payments");

    /// <summary>The four names, the owner login first.</summary>
    public IReadOnlyList<string> All => [Owner, Core, Channels, Payments];
}

/// <summary>The passwords of the four logins, in the same order as <see cref="Logins"/>.</summary>
public sealed record LoginPasswords(string Owner, string Core, string Channels, string Payments)
{
    public IReadOnlyList<string> All => [Owner, Core, Channels, Payments];

    /// <summary>Never shows a password.</summary>
    public override string ToString() => nameof(LoginPasswords);
}
