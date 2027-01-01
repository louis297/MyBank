using System.Diagnostics;
using System.Security.Cryptography;
using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>
/// MG7 R19: two mock runs of the bank that the local Fineract holds, with the real commands, and the second held to the first. It runs only when it is asked for, because
/// it resets the local bank twice and leaves it loaded. Whoever asks says that the local legacy bank is up and holds a baseline, of either bank, that the local bank runs,
/// and that the local bank may be reset. It holds no figure of a bank.
/// </summary>
[NonParallelizable]
public sealed class MockRunChecks
{
    private const string Variable = "MYBANK_TEST_MOCK_RUN";

    private static readonly string[] Parts = ["report", "extract", "profile", "package", "reset", "reference-data", "load", "reconcile"];

    [Test]
    public async Task Two_mock_runs_of_one_legacy_bank_pass_and_write_the_same_files()
    {
        if (Environment.GetEnvironmentVariable(Variable) != "yes")
        {
            Assert.Ignore($"{Variable} does not hold yes. The check resets the local bank twice.");
        }

        var place = Directory.CreateTempSubdirectory("mybank-mock-run-check-").FullName;
        try
        {
            var first = await MockRun(Path.Combine(place, "first"));
            var second = await MockRun(Path.Combine(place, "second"));

            Assert.That(second.Keys, Is.EquivalentTo(first.Keys));
            Assert.That(first.Where(file => second[file.Key] != file.Value).Select(file => file.Key), Is.Empty, "files that the two runs did not write the same");
        }
        finally
        {
            Directory.Delete(place, recursive: true);
        }
    }

    /// <summary>Makes one mock run, holds what it left, and gives the SHA-256 of each file but the log.</summary>
    private static async Task<Dictionary<string, string>> MockRun(string folder)
    {
        var start = new ProcessStartInfo("bash")
        {
            ArgumentList = { Path.Combine(RepositoryRoot.Find(), "mock-run.sh"), folder },
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var (output, error) = (process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        await process.WaitForExitAsync();
        var lines = (await output).Split('\n')[..^1];
        foreach (var line in lines.Where(line => line.Split(' ')[0] is "build" or "part" or "mock-run"))
        {
            await TestContext.Out.WriteLineAsync(line);
        }

        Assert.That(process.ExitCode, Is.Zero, $"{await output}\n{await error}");
        Assert.That(lines.Where(line => line.StartsWith("part ", StringComparison.Ordinal)).Select(line => line.Split(' ')[1]), Is.EqualTo(Parts));
        Assert.That(lines[^1], Does.StartWith("mock-run passes "));
        Assert.That(
            Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName),
            Is.EquivalentTo(new[] { "control-report.txt", "extract", "profile.txt", "package", "reconciliation.txt", "mock-run.log" }));

        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(
            file => Path.GetRelativePath(folder, file), file => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))));
        var report = await File.ReadAllLinesAsync(Path.Combine(folder, "reconciliation.txt"));
        Assert.That(report, Has.One.EqualTo($"package {files["package/control.json"]}"));
        Assert.That(report, Has.One.EqualTo($"extract {files["extract/extract.json"]}"));
        Assert.That(report, Has.One.EqualTo($"control-report {files["control-report.txt"]}"));
        files.Remove("mock-run.log");
        return files;
    }
}
