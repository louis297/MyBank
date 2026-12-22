using MyBank.Testing;

[assembly: Parallelizable(ParallelScope.All)]
[assembly: FixtureLifeCycle(LifeCycle.InstancePerTestCase)]

namespace MyBank.Backends.Fineract.Tests;

/// <summary>Ends the run after the last test of this project (SK2 R27).</summary>
[SetUpFixture]
[FixtureLifeCycle(LifeCycle.SingleInstance)]
public sealed class RunFixture
{
    [OneTimeTearDown]
    public Task EndTheRun() => TestRun.End();
}
