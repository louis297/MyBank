using System.ComponentModel;
using System.Diagnostics;

namespace MyBank.Legacy.Tooling;

/// <summary>The real Docker: the program <c>docker</c> on the machine's PATH, started as a process.</summary>
public sealed class DockerProcess : IDocker
{
    public async Task<DockerResult> Run(
        IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, byte[]? input = null)
    {
        var start = new ProcessStartInfo("docker")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment)
        {
            start.Environment[name] = value;
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new DockerMissingException();
        }
        catch (Win32Exception exception)
        {
            throw new DockerMissingException(exception);
        }

        using (process)
        {
            using var output = new MemoryStream();
            var reading = process.StandardOutput.BaseStream.CopyToAsync(output);
            var error = process.StandardError.ReadToEndAsync();
            if (input is not null)
            {
                await process.StandardInput.BaseStream.WriteAsync(input);
            }

            process.StandardInput.Close();
            await Task.WhenAll(reading, error);
            await process.WaitForExitAsync();
            return new DockerResult(process.ExitCode, output.ToArray(), await error);
        }
    }
}
