namespace MyBank.Migration.Extract.Domain;

/// <summary>MG2 R11: an account number of the bank, as the legacy side reads it.</summary>
internal sealed record AccountNumber
{
    public int Serial => throw new NotImplementedException();

    /// <summary>Whether the new core never issues it.</summary>
    public bool IsFree => throw new NotImplementedException();

    public static AccountNumber? Read(string text) => throw new NotImplementedException();
}
