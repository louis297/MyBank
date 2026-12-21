namespace MyBank.Channels;

/// <summary>The version of the outward contract that the bank serves (CH1 R16), and the header that carries it (R17).</summary>
public static class ContractVersion
{
    /// <summary>The landed version: the one in "Landed" of docs/contracts/README.md. The two change in one commit.</summary>
    public const string Landed = "0.1.0";

    /// <summary>The header that every response to a contract path carries, with the landed version.</summary>
    public const string Header = "MyBank-Contract-Version";
}
