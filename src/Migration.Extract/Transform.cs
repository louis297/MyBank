namespace MyBank.Migration.Extract;

/// <summary>
/// MG9 R5 to R8: the transform. It carries out the mapping spec and its eleven cleansing rules (MG2 R20 to R38), and nothing else
/// decides what a package holds. It is given an extract as the reader read it, and nothing else.
/// </summary>
internal static class Transform
{
    public static Transformed Of(ExtractAsRead extract) => throw new NotImplementedException();
}
