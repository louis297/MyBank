namespace MyBank.Migration.Extract.Domain;

/// <summary>MG2 R10: a customer number, as the legacy side reads it.</summary>
internal sealed record CustomerNumber
{
    /// <summary>Whether the new core never issues it.</summary>
    public bool IsFree => throw new NotImplementedException();

    public static CustomerNumber? Read(string text) => throw new NotImplementedException();
}
