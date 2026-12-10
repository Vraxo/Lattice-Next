sealed record BenchmarkTask(
    string StageId,
    string StageName,
    string Id,
    string Prompt,
    bool ExecutionRequired,
    Dictionary<string, string>? ExecutionFiles,
    string[]? ExecutionArguments);
