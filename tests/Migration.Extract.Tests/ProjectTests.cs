namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R2: what the extract part shows of itself.</summary>
public sealed class ProjectTests
{
    [Test]
    public void The_assembly_has_one_public_type_which_offers_the_verbs()
    {
        Assert.That(typeof(LegacySideVerb).Assembly.GetExportedTypes(), Is.EqualTo(new[] { typeof(LegacySideVerb) }));
    }

    [Test]
    public void The_assembly_refers_to_no_assembly_of_the_bank()
    {
        Assert.That(
            typeof(LegacySideVerb).Assembly.GetReferencedAssemblies().Select(name => name.Name).Where(name => name!.StartsWith("MyBank.", StringComparison.Ordinal)),
            Is.Empty);
    }
}
