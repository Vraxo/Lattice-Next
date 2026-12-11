using System.Diagnostics;
using System.Text;

internal static class PythonExecutionChecker
{
    internal static async Task<PythonCheck> CheckPythonAsync(
        string code,
        bool executionRequired,
        IReadOnlyDictionary<string, string>? executionFiles,
        IReadOnlyList<string>? executionArguments)
    {
        var directory = Path.Combine(Path.GetTempPath(), "lattice-coding-benchmark-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var scriptPath = Path.Combine(directory, "generated.py");
        await File.WriteAllTextAsync(scriptPath, code, new UTF8Encoding(false));

        try
        {
            if (executionFiles is not null)
            {
                foreach (var (relativePath, content) in executionFiles)
                {
                    var fixturePath = Path.GetFullPath(Path.Combine(directory, relativePath));
                    var directoryPrefix = directory.EndsWith(Path.DirectorySeparatorChar)
                        ? directory
                        : directory + Path.DirectorySeparatorChar;
                    if (!fixturePath.StartsWith(directoryPrefix, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException($"Execution fixture path must stay inside the temporary directory: {relativePath}");
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(fixturePath)!);
                    await File.WriteAllTextAsync(fixturePath, content, new UTF8Encoding(false));
                }
            }

            var python = OperatingSystem.IsWindows() ? "python" : "python3";
            var syntax = await RunProcessAsync(python, ["-m", "py_compile", scriptPath], directory);
            if (syntax.ExitCode is null)
            {
                return new PythonCheck("python-unavailable", null, null, syntax.Output);
            }

            if (syntax.ExitCode != 0)
            {
                return new PythonCheck("syntax-invalid", false, syntax.ExitCode, syntax.Output);
            }

            if (!executionRequired)
            {
                return new PythonCheck(
                    "syntax-valid-not-executed",
                    true,
                    null,
                    "Execution skipped because this benchmark task does not require execution.");
            }

            var arguments = new List<string> { scriptPath };
            if (executionArguments is not null)
            {
                arguments.AddRange(executionArguments);
            }

            var execution = await RunProcessAsync(python, arguments, directory);
            if (execution.ExitCode is null)
            {
                return new PythonCheck("python-unavailable", true, null, execution.Output);
            }

            return new PythonCheck(
                execution.ExitCode == 0 ? "smoke-executed" : "execution-needs-review",
                true,
                execution.ExitCode,
                execution.Output);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task<ProcessResult> RunProcessAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return new ProcessResult(null, "Could not start Python.");
            }

            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                return new ProcessResult(null, "Python process exceeded the 15-second timeout.");
            }

            var output = (await stdout) + (await stderr);
            return new ProcessResult(process.ExitCode, output.Trim());
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            return new ProcessResult(null, exception.Message);
        }
    }
}
