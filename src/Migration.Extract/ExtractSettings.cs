namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R6: where Fineract is, and as whom the extract reads it: four environment variables, with the names and the forms
/// that the hosts have for the same four (CH9 R2). A class and not a record: nothing here writes the password.
/// </summary>
internal sealed class ExtractSettings
{
    private const string BaseUrlVariable = "Fineract__BaseUrl";
    private const string TenantVariable = "Fineract__Tenant";
    private const string UserVariable = "Fineract__User";
    private const string PasswordVariable = "Fineract__Password";
    private const int LongestName = 100;
    private const int LongestPassword = 200;

    private ExtractSettings(string baseAddress, string tenant, string user, string password) =>
        (BaseAddress, Tenant, User, Password) = (baseAddress, tenant, user, password);

    /// <summary>The base address of Fineract's API, with no slash at its end.</summary>
    public string BaseAddress { get; }

    public string Tenant { get; }

    public string User { get; }

    public string Password { get; }

    /// <summary>
    /// The settings, or every problem with them, one line each. A problem names its variable and never holds a value: an
    /// address may have a password in it.
    /// </summary>
    public static (ExtractSettings? Settings, IReadOnlyList<string> Problems) Read(Func<string, string?> environment)
    {
        var problems = new List<string>();
        var address = ReadAddress(environment(BaseUrlVariable));
        if (address is null)
        {
            problems.Add($"{BaseUrlVariable}: the base address of Fineract's API is one URL, with http or https, a host, and a path or none; with no user name, query or fragment.");
        }

        var tenant = environment(TenantVariable);
        if (!IsName(tenant))
        {
            problems.Add($"{TenantVariable}: the tenant is 1 to {LongestName} characters, each a letter, a digit, -, . or _.");
        }

        var user = environment(UserVariable);
        if (!IsName(user))
        {
            problems.Add($"{UserVariable}: the user is 1 to {LongestName} characters, each a letter, a digit, -, . or _.");
        }

        var password = environment(PasswordVariable);
        if (password is not { Length: >= 1 and <= LongestPassword } || password.Any(char.IsControl))
        {
            problems.Add($"{PasswordVariable}: the password is 1 to {LongestPassword} characters, none of them a control character.");
        }

        return (problems.Count == 0 ? new ExtractSettings(address!, tenant!, user!, password!) : null, problems);
    }

    private static string? ReadAddress(string? text) =>
        text is not null
        && !text.Any(c => c is '?' or '#' or '@' || char.IsWhiteSpace(c) || char.IsControl(c))
        && Uri.TryCreate(text, UriKind.Absolute, out var address)
        && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
        && address.Host.Length > 0
            ? address.AbsoluteUri.TrimEnd('/')
            : null;

    private static bool IsName(string? text) =>
        text is { Length: >= 1 and <= LongestName } && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_');
}
