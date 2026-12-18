using MyBank.Testing;

[assembly: Parallelizable(ParallelScope.All)]
[assembly: LevelOfParallelism(6)]

namespace MyBank.SchemaApplicator.Tests;

/// <summary>Ends the run after the last test of this project (SK2 R27).</summary>
[SetUpFixture]
public sealed class RunFixture
{
    [OneTimeTearDown]
    public Task EndTheRun() => TestRun.End();
}
