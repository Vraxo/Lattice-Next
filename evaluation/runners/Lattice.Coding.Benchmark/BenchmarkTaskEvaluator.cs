using Lattice.Client;
using Lattice.Runtime;

internal static class BenchmarkTaskEvaluator
{
    internal static async Task<TaskResult> EvaluateAsync(
        LatticeRuntimeClient client,
        BenchmarkTask task)
    {
        await using var session = await client.CreateSessionAsync();
        // The benchmark stage supplies language context; keep each task prompt verbatim
        // while making that shared context explicit to the language parser.
        var submissionPrompt = task.StageId is "python-fundamentals" or "compositional-python"
            ? $"Write a Python program that fulfills this request: {task.Prompt}"
            : task.Prompt;
        var turn = await session.SubmitAsync(submissionPrompt);
        var utterance = turn.Utterances.FirstOrDefault();
        if (turn.Status != LatticeTurnStatus.Completed ||
            utterance?.Kind != LatticeUtteranceResultKind.TaskCompleted)
        {
            return new TaskResult(
                task.Id,
                task.StageId,
                task.Prompt,
                "generation-unhandled",
                utterance?.Message ?? turn.Error ?? "No completed task response.",
                null,
                null,
                null,
                null);
        }

        var code = ExtractPython(utterance.Message ?? string.Empty);
        if (code is null)
        {
            return new TaskResult(
                task.Id,
                task.StageId,
                task.Prompt,
                "no-python-block",
                utterance.Message,
                null,
                null,
                null,
                null);
        }

        var execution = await PythonExecutionChecker.CheckPythonAsync(code, task.ExecutionRequired, task.ExecutionFiles, task.ExecutionArguments);
        return new TaskResult(
            task.Id,
            task.StageId,
            task.Prompt,
            execution.Status,
            null,
            code,
            execution.SyntaxValid,
            execution.ExitCode,
            execution.Output);
    }

    private static string? ExtractPython(string message)
    {
        var lines = message.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            if (lines[index].Trim() != "```python")
            {
                continue;
            }

            var end = Array.IndexOf(lines, "```", index + 1);
            if (end <= index)
            {
                return null;
            }

            return string.Join(Environment.NewLine, lines[(index + 1)..end]);
        }

        return null;
    }
}
