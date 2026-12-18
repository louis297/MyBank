namespace MyBank.SchemaApplicator;

/// <summary>
/// Provisioning, applying or reset refused or failed. Each problem is one line. No message holds a password or
/// a connection string.
/// </summary>
public sealed class SchemaApplicatorException : Exception
{
    public SchemaApplicatorException(IReadOnlyList<string> problems)
        : base(string.Join(Environment.NewLine, problems))
    {
        Problems = problems;
    }

    public SchemaApplicatorException(string problem)
        : this([problem])
    {
    }

    public IReadOnlyList<string> Problems { get; }
}
