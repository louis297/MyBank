namespace MyBank.Migration.Extract;

/// <summary>MG4 R17 to R23: the records of an extract. They hold nothing yet.</summary>
internal static class Records
{
    public static JsonLine Customer(Member customer) => new JsonLine().Text("externalId", customer.Path);

    public static JsonLine Identifier(string? customer, Member identifier) => new JsonLine().Text("client", customer ?? identifier.Path);
}
