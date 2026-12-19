namespace MyBank.Legacy.Tooling;

/// <summary>The two passwords the password store holds (LG1 R12).</summary>
public enum PasswordName
{
    /// <summary>The password of the database role <c>fineract</c>.</summary>
    Database,

    /// <summary>The password of Fineract's user <c>mifos</c>.</summary>
    Api,
}

/// <summary>
/// LG1 R12: one JSON file outside the repository with the local passwords. A password is made the first time it
/// is asked for and never replaced.
/// </summary>
public sealed class PasswordStore
{
    private readonly IRandomSource _random;

    public PasswordStore(string path, IRandomSource random)
    {
        Path = path;
        _random = random;
    }

    /// <summary>The path of the file.</summary>
    public string Path { get; }

    /// <summary><c>mybank-legacy/passwords.json</c> in the user's folder for application data.</summary>
    public static string DefaultPath() => throw new NotImplementedException();

    /// <summary>The password of that name, made and written to the file first if the file lacks it.</summary>
    public string Get(PasswordName name) => string.Empty;
}
