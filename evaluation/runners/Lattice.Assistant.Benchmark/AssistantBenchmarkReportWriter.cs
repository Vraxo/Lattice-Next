using System.Text.Json;

namespace Lattice.Assistant.Benchmark;

/// <summary>Persists the JSON and Markdown benchmark reports.</summary>
internal static class AssistantBenchmarkReportWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    internal static async Task WriteReportAsync(
        BenchmarkRunReport report,
        BenchmarkRunOptions options,
        CancellationToken cancellationToken)
    {
        var jsonDirectory = Path.GetDirectoryName(Path.GetFullPath(options.JsonOutputPath));
        var markdownDirectory = Path.GetDirectoryName(Path.GetFullPath(options.MarkdownOutputPath));

        if (!string.IsNullOrEmpty(jsonDirectory))
        {
            Directory.CreateDirectory(jsonDirectory);
        }

        if (!string.IsNullOrEmpty(markdownDirectory))
        {
            Directory.CreateDirectory(markdownDirectory);
        }

        await File.WriteAllTextAsync(
            options.JsonOutputPath,
            JsonSerializer.Serialize(report, JsonOptions),
            cancellationToken);
        await File.WriteAllTextAsync(
            options.MarkdownOutputPath,
            AssistantBenchmarkMarkdownReport.BuildMarkdown(report),
            cancellationToken);
    }
}
