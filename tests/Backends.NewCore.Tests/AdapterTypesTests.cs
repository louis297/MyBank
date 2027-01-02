namespace MyBank.Backends.NewCore.Tests;

/// <summary>MG1 R1: what a host sees of the adapter.</summary>
public sealed class AdapterTypesTests
{
    [Test]
    public void The_adapter_has_two_public_types() =>
        Assert.That(typeof(NewCoreBackend).Assembly.GetExportedTypes(), Is.EquivalentTo(new[] { typeof(NewCoreBackend), typeof(NewCoreSettings) }));
}
