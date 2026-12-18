namespace MyBank.SchemaApplicator.Tests.Support;

/// <summary>
/// The picture of a database (SK2, "Words used below"): its schemas, objects with the time each was last
/// changed, users, roles, role memberships, permissions, and the rows of its schema journal.
/// </summary>
public static class Picture
{
    public static async Task<IReadOnlyList<string>> Of(string administratorInDatabase)
    {
        var parts = new List<string>();
        parts.AddRange(Tagged("schema", await Sql.Rows(administratorInDatabase,
            "SELECT name, principal_id FROM sys.schemas ORDER BY name")));
        parts.AddRange(Tagged("object", await Sql.Rows(administratorInDatabase,
            "SELECT SCHEMA_NAME(schema_id), name, type, create_date, modify_date FROM sys.objects WHERE is_ms_shipped = 0 ORDER BY 1, 2")));
        parts.AddRange(Tagged("principal", await Sql.Rows(administratorInDatabase,
            "SELECT name, type, sid, create_date, modify_date FROM sys.database_principals ORDER BY name")));
        parts.AddRange(Tagged("member", await Sql.Rows(administratorInDatabase, """
            SELECT role.name, member.name FROM sys.database_role_members AS rm
            JOIN sys.database_principals AS role ON role.principal_id = rm.role_principal_id
            JOIN sys.database_principals AS member ON member.principal_id = rm.member_principal_id
            ORDER BY 1, 2
            """)));
        parts.AddRange(Tagged("permission", await Sql.Rows(administratorInDatabase, """
            SELECT class_desc, major_id, minor_id, USER_NAME(grantee_principal_id), permission_name, state_desc
            FROM sys.database_permissions ORDER BY 1, 2, 3, 4, 5
            """)));
        if (await Sql.Scalar(administratorInDatabase, "SELECT OBJECT_ID(N'dbo.SchemaJournal')") is not null)
        {
            parts.AddRange(Tagged("journal", await Sql.Rows(administratorInDatabase,
                "SELECT Number, Name, Hash, AppliedAt FROM dbo.SchemaJournal ORDER BY Number")));
        }

        return parts;
    }

    private static IEnumerable<string> Tagged(string tag, IEnumerable<string> rows) => rows.Select(row => $"{tag}: {row}");
}
