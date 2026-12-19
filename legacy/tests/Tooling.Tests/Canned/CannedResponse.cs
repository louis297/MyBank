namespace MyBank.Legacy.Tooling.Tests;

/// <summary>A body kept as a file of the test project, under Canned/, made from the shapes of the LG1 spec.</summary>
public static class Canned
{
    public static byte[] Body(string name) =>
        File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Canned", name + ".json"));

    public static string Text(string name) => System.Text.Encoding.UTF8.GetString(Body(name));
}
