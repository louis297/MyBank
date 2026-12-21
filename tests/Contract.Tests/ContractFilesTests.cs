namespace MyBank.Contract.Tests;

/// <summary>CH1 R12: every check runs on the real files and finds nothing.</summary>
public sealed class ContractFilesTests
{
    [Test]
    public void The_real_files_give_no_failure() => FailureAssert.None(ContractChecks.Run(RepositoryRoot.Find()));
}
