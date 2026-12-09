using System.Text;

namespace Lattice.Assistant.Benchmark;

/// <summary>Renders the human-readable Markdown report.</summary>
internal static class AssistantBenchmarkMarkdownReport
{
    internal static string BuildMarkdown(BenchmarkRunReport report)
    {
        var builder = new StringBuilder();
        builder.AppendLine("# Lattice assistant benchmark results");
        builder.AppendLine();
        builder.AppendLine($"> Benchmark: **{Escape(report.BenchmarkTitle)}** · status: `{Escape(report.BenchmarkStatus)}`");
        builder.AppendLine($"> Started: {report.StartedAtUtc:O} · completed: {report.CompletedAtUtc:O}");
        builder.AppendLine();
        builder.AppendLine("## Run summary");
        builder.AppendLine();
        builder.AppendLine($"- Prompts: {report.PromptCount}");
        builder.AppendLine($"- Repetitions per prompt: {report.RepeatCount}");
        builder.AppendLine($"- Executed runs: {report.ExecutedRuns}");
        builder.AppendLine($"- Substantive answers (human-reviewed): {report.SubstantiveAnswerRuns}");
        builder.AppendLine($"- Answered (QuestionAnswered output): {report.AnsweredRuns}");
        builder.AppendLine($"- Handled: {report.HandledRuns}");
        builder.AppendLine($"- Unhandled: {report.UnhandledRuns}");
        builder.AppendLine($"- Runner errors: {report.RunnerErrorRuns}");
        builder.AppendLine($"- Average latency: {report.AverageLatencyMilliseconds:0} ms");
        builder.AppendLine($"- Stability: {(report.RepeatCount < 2 ? "not measured" : $"{report.StablePromptCount}/{report.PromptCount} prompts produced identical turn output across repetitions")}");
        builder.AppendLine();
        builder.AppendLine("**Scoring:** “Substantive answers” counts only prompts explicitly marked `substantive_answer_reviewed: true` after human inspection, and only while the current run still produces a non-empty `QuestionAnswered` response. New answers do not count until reviewed. “Answered” is the raw `QuestionAnswered` output count; “Handled” means the CLI completed the turn without rejecting it and also includes unavailable-knowledge responses and retained objectives. Human review of substantive output does not imply every factual claim has been independently verified.");
        builder.AppendLine();
        AppendGroupTable(builder, "By category", report.Categories);
        AppendGroupTable(builder, "By evaluation layer", report.EvaluationLayers);
        builder.AppendLine("## Prompt results");
        builder.AppendLine();
        builder.AppendLine("| ID | Category | Layer | Runs | Outcome | Stability |");
        builder.AppendLine("|---|---|---|---:|---|---|");

        foreach (var group in report.Results.GroupBy(item => item.Id, StringComparer.Ordinal))
        {
            var first = group.First();
            var handled = group.Count(item => item.RunStatus == "Handled");
            var answered = group.Count(AssistantBenchmarkPromptRunner.IsAnswered);
            var substantive = group.Count(AssistantBenchmarkPromptRunner.IsSubstantiveAnswer);
            var signatures = group.Select(item => item.OutcomeSignature).Distinct(StringComparer.Ordinal).Count();
            var stability = report.RepeatCount < 2
                ? "not measured"
                : group.Count() < report.RepeatCount
                    ? "incomplete"
                    : signatures == 1 && group.All(item => item.OutcomeSignature is not null)
                        ? "stable"
                        : "varied";
            builder.AppendLine(
                $"| `{Escape(first.Id)}` | {Escape(first.Category)} | {Escape(first.EvaluationLayer)} | {group.Count()} | {substantive}/{group.Count()} substantive; {answered}/{group.Count()} answered; {handled}/{group.Count()} handled | {stability} |");
        }

        builder.AppendLine();
        builder.AppendLine("## Individual outputs");
        foreach (var result in report.Results)
        {
            builder.AppendLine();
            builder.AppendLine($"### {Escape(result.Id)} · repetition {result.Repetition}");
            builder.AppendLine();
            builder.AppendLine($"**Prompt:** {Escape(result.Prompt)}");
            builder.AppendLine();
            builder.AppendLine($"- Category: {Escape(result.Category)}");
            builder.AppendLine($"- Layer: {Escape(result.EvaluationLayer)}");
            builder.AppendLine($"- Status: {result.RunStatus} (exit {result.ExitCode})");
            builder.AppendLine($"- Turn: {result.TurnStatus ?? "no turn result"}");
            builder.AppendLine($"- Utterances: {(result.UtteranceKinds.Count == 0 ? "none" : string.Join(", ", result.UtteranceKinds))}");
            builder.AppendLine($"- Substantive answer reviewed: {(result.SubstantiveAnswerReviewed ? "yes" : "no")}");
            builder.AppendLine($"- Latency: {result.LatencyMilliseconds:0} ms");
            if (!string.IsNullOrWhiteSpace(result.ResponseSummary))
            {
                builder.AppendLine();
                builder.AppendLine(Escape(result.ResponseSummary));
            }
            if (!string.IsNullOrWhiteSpace(result.Error))
            {
                builder.AppendLine();
                builder.AppendLine($"Error: {Escape(result.Error)}");
            }
        }

        builder.AppendLine();
        builder.AppendLine("## Reproducibility");
        builder.AppendLine();
        builder.AppendLine($"- Execution: {Escape(report.ExecutionMode)}");
        builder.AppendLine($"- Benchmark SHA-256: `{report.BenchmarkSha256}`");
        builder.AppendLine("- Every run starts a fresh session; knowledge and conversational state do not carry between prompts or repetitions.");
        builder.AppendLine("- Full CLI JSON and standard-error output are retained in the companion JSON report.");
        return builder.ToString();
    }
    private static void AppendGroupTable(
        StringBuilder builder,
        string title,
        IReadOnlyList<BenchmarkGroupSummary> groups)
    {
        builder.AppendLine($"## {title}");
        builder.AppendLine();
        builder.AppendLine("| Group | Runs | Substantive | Answered | Handled | Unhandled | Avg. latency |");
        builder.AppendLine("|---|---:|---:|---:|---:|---:|---:|");

        foreach (var group in groups)
        {
            builder.AppendLine(
                $"| {Escape(group.Name)} | {group.Runs} | {group.SubstantiveAnswerRuns} | {group.AnsweredRuns} | {group.HandledRuns} | {group.UnhandledRuns} | {group.AverageLatencyMilliseconds:0} ms |");
        }

        builder.AppendLine();
    }
    private static string Escape(string value) =>
        value.Replace("|", "\\|", StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal);
}
