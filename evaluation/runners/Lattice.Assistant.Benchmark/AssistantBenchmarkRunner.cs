using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Lattice.Assistant.Benchmark;

/// <summary>Orchestrates a benchmark run and summarises its results.</summary>
public static class AssistantBenchmarkRunner
{
    public static async Task<BenchmarkRunReport> RunAsync(
        BenchmarkRunOptions options,
        CancellationToken cancellationToken = default,
        Action<BenchmarkRunResult>? onRunCompleted = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Repeat is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Repeat must be between 1 and 100.");
        }

        var benchmarkBytes = await File.ReadAllBytesAsync(options.BenchmarkPath, cancellationToken);
        var benchmark = JsonSerializer.Deserialize<BenchmarkDocument>(benchmarkBytes)
            ?? throw new JsonException("The benchmark document is empty.");

        if (benchmark.SchemaVersion != 1 || benchmark.Records.Count == 0)
        {
            throw new JsonException("Expected benchmark schema version 1 with at least one source record.");
        }

        if (benchmark.Records.Any(item =>
            string.IsNullOrWhiteSpace(item.Id) ||
            string.IsNullOrWhiteSpace(item.Prompt) ||
            string.IsNullOrWhiteSpace(item.Category) ||
            string.IsNullOrWhiteSpace(item.EvaluationLayer)))
        {
            throw new JsonException("Every benchmark record must have an ID, prompt, category, and evaluation layer.");
        }

        if (benchmark.Records.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != benchmark.Records.Count)
        {
            throw new JsonException("Benchmark record IDs must be unique.");
        }

        var selectedRecords = benchmark.Records
            .Where(item => options.Category is null ||
                string.Equals(item.Category, options.Category, StringComparison.OrdinalIgnoreCase))
            .Where(item => options.EvaluationLayer is null ||
                string.Equals(item.EvaluationLayer, options.EvaluationLayer, StringComparison.OrdinalIgnoreCase))
            .Where(item => options.Ids is null || options.Ids.Count == 0 || options.Ids.Contains(item.Id))
            .ToArray();

        if (selectedRecords.Length == 0)
        {
            throw new InvalidOperationException("No benchmark prompts matched the requested filters.");
        }

        var startedAt = DateTimeOffset.UtcNow;
        var timer = Stopwatch.StartNew();
        var results = new List<BenchmarkRunResult>(selectedRecords.Length * options.Repeat);

        var wasCancelled = false;

        try
        {
            for (var repetition = 1; repetition <= options.Repeat; repetition++)
            {
                foreach (var item in selectedRecords)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var result = await AssistantBenchmarkPromptRunner.RunPromptAsync(item, repetition, cancellationToken);
                    results.Add(result);
                    onRunCompleted?.Invoke(result);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            wasCancelled = true;
        }

        timer.Stop();
        var handledRuns = results.Count(item => item.RunStatus == "Handled");
        var answeredRuns = results.Count(AssistantBenchmarkPromptRunner.IsAnswered);
        var substantiveAnswerRuns = results.Count(AssistantBenchmarkPromptRunner.IsSubstantiveAnswer);
        var runnerErrorRuns = results.Count(item => item.RunStatus == "RunnerError");
        var categories = AssistantBenchmarkPromptRunner.Summarize(results, item => item.Category);
        var layers = AssistantBenchmarkPromptRunner.Summarize(results, item => item.EvaluationLayer);
        var stablePromptCount = options.Repeat < 2
            ? 0
            : results
                .GroupBy(item => item.Id, StringComparer.Ordinal)
                .Count(group =>
                    group.Count() == options.Repeat &&
                    group.All(item => item.OutcomeSignature is not null) &&
                    group.Select(item => item.OutcomeSignature).Distinct(StringComparer.Ordinal).Count() == 1);

        var report = new BenchmarkRunReport(
            startedAt,
            DateTimeOffset.UtcNow,
            Path.GetFullPath(options.BenchmarkPath),
            benchmark.Title,
            benchmark.Status,
            Convert.ToHexString(SHA256.HashData(benchmarkBytes)),
            "Lattice.Cli.RunAsync; in-process production CLI; fresh session for every prompt repetition",
            options.Repeat,
            selectedRecords.Length,
            results.Count,
            handledRuns,
            answeredRuns,
            substantiveAnswerRuns,
            results.Count - handledRuns,
            runnerErrorRuns,
            stablePromptCount,
            results.Count == 0 ? 0 : results.Average(item => item.LatencyMilliseconds),
            categories,
            layers,
            results);

        await AssistantBenchmarkReportWriter.WriteReportAsync(report, options, CancellationToken.None);

        if (wasCancelled)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        return report;
    }

    public static string FormatSummary(BenchmarkRunReport report)
    {
        var stability = report.RepeatCount < 2
            ? "not measured (one repetition)"
            : $"{report.StablePromptCount}/{report.PromptCount} prompts stable across repetitions";

        return $"Completed {report.ExecutedRuns} runs across {report.PromptCount} prompts. " +
            $"{report.SubstantiveAnswerRuns} substantive answers; {report.AnsweredRuns} answered; " +
            $"{report.HandledRuns} handled; {report.UnhandledRuns} unhandled; " +
            $"{report.RunnerErrorRuns} runner errors. Stability: {stability}. " +
            $"Average latency: {report.AverageLatencyMilliseconds:0} ms.";
    }
}
