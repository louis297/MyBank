namespace MyBank.SchemaApplicator;

/// <summary>A schema script: a file name and the bytes of the file (SK2 R3).</summary>
public sealed class Script
{
    public Script(string fileName, byte[] bytes)
    {
        FileName = fileName;
        Bytes = bytes;
    }

    public string FileName { get; }

    public byte[] Bytes { get; }

    /// <summary>The four digits of the name read as a number, or null when the name is not of the right form.</summary>
    public int? Number => throw new NotImplementedException();

    /// <summary>The SHA-256 of the bytes, after every CR LF pair has been replaced by LF.</summary>
    public byte[] Hash => throw new NotImplementedException();

    /// <summary>True when a file name is NNNN_short_title.sql and at most 100 characters long.</summary>
    public static bool HasValidName(string fileName) => throw new NotImplementedException();
}
