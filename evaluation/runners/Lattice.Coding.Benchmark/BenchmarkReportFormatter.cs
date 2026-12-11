using System.Text;

internal static class BenchmarkReportFormatter
{
    internal static string BuildMarkdown(BenchmarkReport report)
    {
        var builder = new StringBuilder();
        builder.AppendLine("# Lattice Python coding benchmark");
        builder.AppendLine();
        builder.AppendLine($"- Evaluated: {report.EvaluatedAt:O}");
        builder.AppendLine($"- Tasks: {report.TaskCount}");
        builder.AppendLine($"- Code generated: {report.GeneratedCount}/{report.TaskCount}");
        builder.AppendLine($"- Syntax valid: {report.SyntaxValidCount}/{report.TaskCount}");
        builder.AppendLine($"- Smoke execution succeeded: {report.ExecutionSucceededCount}/{report.TaskCount}");
        builder.AppendLine();
        builder.AppendLine($"> {report.ScoringNote}");
        builder.AppendLine();
        builder.AppendLine("| Task | Stage | Status | Syntax | Exit code |");
        builder.AppendLine("|---|---|---|---:|---:|");
        foreach (var result in report.Results)
        {
            builder.AppendLine($"| {result.Id} | {result.StageId} | {result.Status} | {result.SyntaxValid?.ToString() ?? "—"} | {result.ExecutionExitCode?.ToString() ?? "—"} |");
        }

        foreach (var result in report.Results)
        {
            builder.AppendLine();
            builder.AppendLine($"## {result.Id}");
            builder.AppendLine();
            builder.AppendLine($"**Prompt:** {result.Prompt}");
            builder.AppendLine();
            if (result.GeneratedCode is not null)
            {
                builder.AppendLine("```python");
                builder.AppendLine(result.GeneratedCode);
                builder.AppendLine("```");
            }
            else
            {
                builder.AppendLine(result.Response ?? "No response.");
            }

            if (!string.IsNullOrWhiteSpace(result.ExecutionOutput))
            {
                builder.AppendLine();
                builder.AppendLine("**Python output / diagnostic:**");
                builder.AppendLine();
                builder.AppendLine("```text");
                builder.AppendLine(result.ExecutionOutput);
                builder.AppendLine("```");
            }
        }

        return builder.ToString();
    }
}
