using MyBank.SchemaApplicator.Tests.Support;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R2: the assembly carries the files of database/schema/.</summary>
public sealed class CarriedSetTests
{
    [Test]
    public void The_carried_set_holds_the_files_of_the_schema_folder_with_the_same_names_and_bytes_and_nothing_more()
    {
        var files = Directory.GetFiles(RepositoryRoot.SchemaFolder)
            .Order(StringComparer.Ordinal)
            .Select(path => (Path.GetFileName(path), Convert.ToHexString(File.ReadAllBytes(path))))
            .ToList();

        var carried = ScriptSet.Carried.Select(script => (script.FileName, Convert.ToHexString(script.Bytes))).ToList();

        Assert.That(files, Is.Not.Empty);
        Assert.That(carried, Is.EqualTo(files));
    }

    [Test]
    public void The_first_script_is_the_module_schemas_and_roles()
    {
        Assert.That(ScriptSet.Carried[0].FileName, Is.EqualTo("0001_module_schemas_and_roles.sql"));
    }
}
