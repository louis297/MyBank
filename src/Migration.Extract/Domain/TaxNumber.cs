namespace MyBank.Migration.Extract.Domain;

/// <summary>MG2 R12: what a text is, as a tax number.</summary>
internal enum TaxNumberSpelling
{
    Read,
    Spelled,
    Fails,
    Text,
}

/// <summary>MG2 R12: a tax number, as the legacy side reads it.</summary>
internal sealed class TaxNumber
{
    public TaxNumberSpelling Spelling => throw new NotImplementedException();

    public string? Number => throw new NotImplementedException();

    public static TaxNumber Of(string text) => throw new NotImplementedException();
}
