namespace MyBank.Backends.Port.Domain;

/// <summary>
/// What a movement is (CH2 R20): money paid in or out, interest the core paid or charged, or tax the core withheld.
/// </summary>
public enum MovementKind
{
    Ordinary,
    Interest,
    Tax,
}
