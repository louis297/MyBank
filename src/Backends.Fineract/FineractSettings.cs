namespace MyBank.Backends.Fineract;

/// <summary>
/// Where Fineract is, and as whom the adapter reads it (CH9 R2): four settings that a host reads. A class and not a record: nothing here writes the
/// password (R3).
/// </summary>
public sealed class FineractSettings
{
    private const string BaseUrlName = "Fineract:BaseUrl";
    private const string TenantName = "Fineract:Tenant";
    private const string UserName = "Fineract:User";
    private const string PasswordName = "Fineract:Password";
    private const int LongestName = 100;
    private const int LongestPassword = 200;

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

    /// <summary>
    /// Each problem with the four settings, as one line that names the variable. It never holds a value: an address may
    /// have a password in it.
    /// </summary>
    /// <param name="setting">Gives a setting by its name, or null when there is none (R5).</param>
    public static IReadOnlyList<string> Check(Func<string, string?> setting)
    {
        var problems = new List<string>();
        if (ReadBaseAddress(setting(BaseUrlName)) is null)
        {
            problems.Add($"{Variable(BaseUrlName)}: the base address of Fineract's API is one URL, with http or https, a host, and a path or none; with no user name, query or fragment.");
        }

        if (!IsName(setting(TenantName)))
        {
            problems.Add($"{Variable(TenantName)}: the tenant is 1 to {LongestName} characters, each a letter, a digit, -, . or _.");
        }

        if (!IsName(setting(UserName)))
        {
            problems.Add($"{Variable(UserName)}: the user is 1 to {LongestName} characters, each a letter, a digit, -, . or _.");
        }

        if (!IsPassword(setting(PasswordName)))
        {
            problems.Add($"{Variable(PasswordName)}: the password is 1 to {LongestPassword} characters, none of them a control character.");
        }

        return problems;
    }

    /// <summary>The settings, when <see cref="Check"/> found no problem with them.</summary>
    public static FineractSettings From(Func<string, string?> setting) => Check(setting) is [var problem, ..]
        ? throw new InvalidOperationException(problem)
        : new FineractSettings(ReadBaseAddress(setting(BaseUrlName))!, setting(TenantName)!, setting(UserName)!, setting(PasswordName)!);

    /// <summary>The address with no slash at its end, or null when the text is outside the form of R2.</summary>
    private static Uri? ReadBaseAddress(string? text) =>
        text is not null
        && !text.Any(c => c is '?' or '#' or '@' || char.IsWhiteSpace(c) || char.IsControl(c))
        && Uri.TryCreate(text, UriKind.Absolute, out var address)
        && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
        && address.Host.Length > 0
            ? new Uri(address.AbsoluteUri.TrimEnd('/'))
            : null;

    private static bool IsName(string? text) =>
        text is { Length: >= 1 and <= LongestName } && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_');

    private static bool IsPassword(string? text) => text is { Length: >= 1 and <= LongestPassword } && !text.Any(char.IsControl);

    private static string Variable(string name) => name.Replace(":", "__", StringComparison.Ordinal);
}
