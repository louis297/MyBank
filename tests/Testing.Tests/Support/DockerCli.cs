using System.Diagnostics;
using System.Text.Json;

namespace MyBank.Testing.Tests.Support;

/// <summary>Asks the Docker CLI about a container.</summary>
public static class DockerCli
{
    /// <summary>The image and the environment a container was made with, or null when there is no such container.</summary>
    public static async Task<ContainerFacts?> Inspect(string containerId)
    {
        var start = new ProcessStartInfo("docker", ["inspect", "--format", "{{json .Config}}", containerId])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("docker did not start.");
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
        {
            return null;
        }

        using var config = JsonDocument.Parse(output);
        var image = config.RootElement.GetProperty("Image").GetString() ?? string.Empty;
        var environment = config.RootElement.GetProperty("Env").EnumerateArray()
            .Select(entry => entry.GetString() ?? string.Empty)
            .ToList();
        return new ContainerFacts(image, environment);
    }
}

public sealed record ContainerFacts(string Image, IReadOnlyList<string> Environment);
