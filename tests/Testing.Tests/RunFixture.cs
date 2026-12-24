using MyBank.Testing;

[assembly: LevelOfParallelism(6)]

namespace MyBank.Testing.Tests;

/// <summary>Ends the run after the last test of this project (SK2 R27).</summary>
[SetUpFixture]
public sealed class RunFixture
{
    [OneTimeTearDown]
    public Task EndTheRun() => TestRun.End();
}
