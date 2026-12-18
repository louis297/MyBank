using MyBank.SchemaApplicator.Tests.Checks;

namespace MyBank.SchemaApplicator.Tests.Support;

/// <summary>
/// A folder of scripts made to break a rule (SK roadmap, principle 4): it starts as the full set, a test changes
/// one thing, and the folder is written to a temporary place and checked there.
/// </summary>
public sealed class ScriptCase : IDisposable
{
    public const string Ledger = "0002_ledger_entries.sql";
    public const string Accounts = "0003_account_entries.sql";
    public const string Statements = "0004_statement_entries.sql";
    public const string Kinds = "0005_payment_kinds.sql";
    public const string First = "0001_module_schemas_and_roles.sql";

    private readonly SortedDictionary<string, string> _files = new(StringComparer.Ordinal);
    private readonly List<string> _folders = [];
    private readonly List<string> _written = [];

    public static ScriptCase Full()
    {
        var scriptCase = new ScriptCase();
        foreach (var script in Scripts.Full)
        {
            scriptCase._files[script.FileName] = Applying.TextOf(script);
        }

        return scriptCase;
    }

    public string Text(string file) => _files[file];

    /// <summary>Replaces one piece of text that occurs exactly once in a file.</summary>
    public ScriptCase Replace(string file, string oldText, string newText)
    {
        var text = _files[file];
        var at = text.IndexOf(oldText, StringComparison.Ordinal);
        if (at < 0 || text.IndexOf(oldText, at + 1, StringComparison.Ordinal) >= 0)
        {
            throw new ArgumentException($"'{oldText}' does not occur exactly once in {file}.");
        }

        _files[file] = text[..at] + newText + text[(at + oldText.Length)..];
        return this;
    }

    public ScriptCase Append(string file, string text)
    {
        _files[file] += text;
        return this;
    }

    public ScriptCase Add(string file, string text)
    {
        _files.Add(file, text);
        return this;
    }

    public ScriptCase Remove(string file)
    {
        _files.Remove(file);
        return this;
    }

    public ScriptCase AddFolder(string name)
    {
        _folders.Add(name);
        return this;
    }

    /// <summary>The line of a file on which a piece of text first occurs.</summary>
    public int LineOf(string file, string text)
    {
        var at = _files[file].IndexOf(text, StringComparison.Ordinal);
        if (at < 0)
        {
            throw new ArgumentException($"'{text}' is not in {file}.");
        }

        return _files[file][..at].Count(c => c == '\n') + 1;
    }

    public IReadOnlyList<ScriptFailure> Failures()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mybank-scripts-" + Guid.NewGuid().ToString("N"));
        _written.Add(folder);
        Directory.CreateDirectory(folder);
        foreach (var (name, text) in _files)
        {
            File.WriteAllText(Path.Combine(folder, name), text);
        }

        foreach (var name in _folders)
        {
            Directory.CreateDirectory(Path.Combine(folder, name));
        }

        return ScriptChecks.Run(folder);
    }

    public void Dispose()
    {
        foreach (var folder in _written.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
