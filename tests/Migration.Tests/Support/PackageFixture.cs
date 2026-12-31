using MyBank.Migration.Packages;

namespace MyBank.Migration.Tests.Support;

/// <summary>A folder of the test's own, outside the repository, in which it writes a package.</summary>
public abstract class PackageFixture
{
    /// <summary>A folder of the test's own, which exists, under the system's folder for temporary files.</summary>
    protected string Place { get; private set; } = null!;

    /// <summary>The folder of the package that a test writes.</summary>
    protected string Folder => Path.Combine(Place, "package");

    [SetUp]
    public void MakeAPlace() => Place = Directory.CreateTempSubdirectory("mybank-load-").FullName;

    [TearDown]
    public void RemoveIt() => Directory.Delete(Place, recursive: true);

    /// <summary>The message with which a reading refuses the package that lies in the folder. It fails when the reading refuses none.</summary>
    protected static async Task<string> RefusalOf(Func<Task> reading)
    {
        PackageRefused? refused = null;
        try
        {
            await reading();
        }
        catch (PackageRefused thrown)
        {
            refused = thrown;
        }
        catch (NotImplementedException)
        {
            // Nothing is built yet: the assertion below says so.
        }

        Assert.That(refused, Is.Not.Null, "the package is refused");
        return refused!.Message;
    }
}
