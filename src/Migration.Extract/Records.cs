namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R17 to R23: the records of an extract, one method for each kind. Each gives one line: every member of the kind's
/// table in the spec, in the order of the table, in Fineract's words and with no id of Fineract's.
/// </summary>
internal static class Records
{
    public static JsonLine Customer(Member customer)
    {
        var timeline = customer["timeline"];
        return new JsonLine()
            .Text("externalId", customer["externalId"].TextOrNull())
            .Text("status", customer["status"]["code"].Text())
            .Text("legalForm", customer["legalForm"]["code"].TextOrNull())
            .Text("firstname", customer["firstname"].TextOrNull())
            .Text("lastname", customer["lastname"].TextOrNull())
            .Text("fullname", customer["fullname"].TextOrNull())
            .Text("displayName", customer["displayName"].TextOrNull())
            .Text("activationDate", customer["activationDate"].DateOrNull())
            .Text("submittedOnDate", timeline["submittedOnDate"].DateOrNull())
            .Text("activatedOnDate", timeline["activatedOnDate"].DateOrNull())
            .Text("closedOnDate", timeline["closedOnDate"].DateOrNull());
    }

    public static JsonLine Identifier(string? customer, Member identifier) => new JsonLine()
        .Text("client", customer)
        .Text("documentType", identifier["documentType"]["name"].Text())
        .Text("documentKey", identifier["documentKey"].Text())
        .Text("status", identifier["status"].Text());

    /// <summary>MG4 R18: an account. It holds its number alone yet.</summary>
    public static JsonLine Account(Member account, string? customer, string? product) =>
        new JsonLine().Text("externalId", account["externalId"].TextOrNull() ?? customer ?? product);
}
