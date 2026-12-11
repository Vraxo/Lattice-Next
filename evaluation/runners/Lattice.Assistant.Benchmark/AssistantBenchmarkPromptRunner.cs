using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lattice.Cli;

namespace Lattice.Assistant.Benchmark;

/// <summary>Runs one benchmark prompt through the production CLI and derives its metrics.</summary>
internal static class AssistantBenchmarkPromptRunner
{
    internal static async Task<BenchmarkRunResult> RunPromptAsync(
        BenchmarkRecord item,
        int repetition,
        CancellationToken cancellationToken)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var timer = Stopwatch.StartNew();

        try
        {
            var exitCode = await LatticeCli.RunAsync(
                ["--format", "json", "--", item.Prompt],
                new StringReader(string.Empty),
                output,
                error,
                standardInputIsRedirected: false,
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            timer.Stop();

            using var document = JsonDocument.Parse(output.ToString());
            var root = document.RootElement;
            var cliSuccess = root.TryGetProperty("success", out var successElement) &&
                successElement.ValueKind == JsonValueKind.True;
            var turn = root.TryGetProperty("turn", out var turnElement) &&
                turnElement.ValueKind == JsonValueKind.Object
                    ? turnElement
                    : default;
            var turnStatus = GetString(turn, "status");
            var utteranceKinds = new List<string>();
            var responseParts = new List<string>();
            var hasNonEmptyAnswerMessage = false;

            if (turn.ValueKind == JsonValueKind.Object &&
                turn.TryGetProperty("utterances", out var utterances) &&
                utterances.ValueKind == JsonValueKind.Array)
            {
                foreach (var utterance in utterances.EnumerateArray())
                {
                    var kind = GetString(utterance, "kind");
                    if (kind is not null)
                    {
                        utteranceKinds.Add(kind);
                    }

                    var message = GetString(utterance, "message");
                    if (string.Equals(kind, "QuestionAnswered", StringComparison.Ordinal) &&
                        !string.IsNullOrWhiteSpace(message))
                    {
                        hasNonEmptyAnswerMessage = true;
                    }

                    var meaning = GetString(utterance, "meaning");
                    var truthValue = GetString(utterance, "truthValue");
                    var response = message ?? meaning ?? truthValue;

                    if (!string.IsNullOrWhiteSpace(response))
                    {
                        responseParts.Add(response);
                    }
                }
            }

            var runStatus = exitCode == 0 && cliSuccess ? "Handled" : "Rejected";
            var signature = turn.ValueKind == JsonValueKind.Object
                ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{exitCode}|{cliSuccess}|{turn.GetRawText()}")))
                : null;

            return new BenchmarkRunResult(
                item.Id,
                item.Prompt,
                item.Category,
                item.EvaluationLayer,
                item.SubstantiveAnswerReviewed,
                hasNonEmptyAnswerMessage,
                repetition,
                exitCode,
                cliSuccess,
                runStatus,
                turnStatus,
                utteranceKinds,
                string.Join(" | ", responseParts),
                GetString(root, "error"),
                signature,
                timer.Elapsed.TotalMilliseconds,
                output.ToString(),
                error.ToString());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            timer.Stop();
            return new BenchmarkRunResult(
                item.Id,
                item.Prompt,
                item.Category,
                item.EvaluationLayer,
                item.SubstantiveAnswerReviewed,
                false,
                repetition,
                -1,
                false,
                "RunnerError",
                null,
                Array.Empty<string>(),
                string.Empty,
                exception.Message,
                null,
                timer.Elapsed.TotalMilliseconds,
                output.ToString(),
                error.ToString());
        }
    }

    internal static bool IsAnswered(BenchmarkRunResult result) =>
        result.UtteranceKinds.Contains("QuestionAnswered", StringComparer.Ordinal);

    internal static bool IsSubstantiveAnswer(BenchmarkRunResult result) =>
        result.SubstantiveAnswerReviewed &&
        IsAnswered(result) &&
        result.HasNonEmptyAnswerMessage;

    internal static IReadOnlyList<BenchmarkGroupSummary> Summarize(
        IReadOnlyList<BenchmarkRunResult> results,
        Func<BenchmarkRunResult, string> keySelector) =>
        results
            .GroupBy(keySelector, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => new BenchmarkGroupSummary(
                group.Key,
                group.Count(),
                group.Count(item => item.RunStatus == "Handled"),
                group.Count(IsAnswered),
                group.Count(IsSubstantiveAnswer),
                group.Count(item => item.RunStatus != "Handled"),
                group.Average(item => item.LatencyMilliseconds)))
            .ToArray();
    internal static string? GetString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
