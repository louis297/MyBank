namespace MyBank.Contract.Tests;

/// <summary>Asserts about the failures a check gave back.</summary>
public static class FailureAssert
{
    /// <summary>Some failure is about the file, and its place and what it says hold every one of the words.</summary>
    public static void Has(IReadOnlyList<ContractFailure> failures, string file, params string[] words)
    {
        var found = failures.Any(failure =>
            failure.File == file &&
            words.All(word => (failure.Place + " " + failure.What).Contains(word, StringComparison.Ordinal)));
        Assert.That(
            found,
            Is.True,
            $"No failure about {file} that says {string.Join(", ", words.Select(word => $"'{word}'"))}. The failures:\n" +
            string.Join("\n", failures));
    }

    public static void None(IReadOnlyList<ContractFailure> failures) =>
        Assert.That(failures, Is.Empty, string.Join("\n", failures));
}
