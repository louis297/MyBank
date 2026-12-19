using System.Text.Json;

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
/// is asked for and never replaced. Only the file's owner may read or write it.
/// </summary>
public sealed class PasswordStore
{
    private static readonly JsonWriterOptions Indented = new() { Indented = true };

    private readonly IRandomSource _random;

    public PasswordStore(string path, IRandomSource random)
    {
        Path = path;
        _random = random;
    }

    /// <summary>The path of the file.</summary>
    public string Path { get; }

    /// <summary><c>mybank-legacy/passwords.json</c> in the user's folder for application data.</summary>
    public static string DefaultPath() =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
            "mybank-legacy",
            "passwords.json");

    /// <summary>The password of that name, made and written to the file first if the file lacks it.</summary>
    public string Get(PasswordName name)
    {
        var held = Read();
        if (held.TryGetValue(name, out var password))
        {
            return password;
        }

        password = PasswordMaker.Make(_random);
        held[name] = password;
        Write(held);
        return password;
    }

    /// <summary>The password of that name, or null when the file or the password is missing. Makes nothing.</summary>
    public string? Find(PasswordName name) => Read().GetValueOrDefault(name);

    private Dictionary<PasswordName, string> Read()
    {
        var held = new Dictionary<PasswordName, string>();
        if (!File.Exists(Path))
        {
            return held;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(Path));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw NotReadable(null);
            }

            foreach (var name in Enum.GetValues<PasswordName>())
            {
                if (!document.RootElement.TryGetProperty(Key(name), out var value))
                {
                    continue;
                }

                if (value.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(value.GetString()))
                {
                    throw NotReadable(null);
                }

                held[name] = value.GetString()!;
            }

            return held;
        }
        catch (JsonException)
        {
            // The parser's message may quote the file, so it is not kept.
            throw NotReadable(null);
        }
        catch (IOException exception)
        {
            throw NotReadable(exception);
        }
    }

    private void Write(Dictionary<PasswordName, string> held)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var stream = new FileStream(Path, options))
        using (var writer = new Utf8JsonWriter(stream, Indented))
        {
            writer.WriteStartObject();
            foreach (var name in Enum.GetValues<PasswordName>())
            {
                if (held.TryGetValue(name, out var password))
                {
                    writer.WriteString(Key(name), password);
                }
            }

            writer.WriteEndObject();
        }

        if (!OperatingSystem.IsWindows())
        {
            // UnixCreateMode applies only to a file that is made, not to one that is there already.
            File.SetUnixFileMode(Path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private static string Key(PasswordName name) => name switch
    {
        PasswordName.Database => "database",
        PasswordName.Api => "api",
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private ToolingException NotReadable(Exception? inner) =>
        new($"The password store {Path} cannot be read as a JSON object of passwords. It was left as it is.", inner);
}
