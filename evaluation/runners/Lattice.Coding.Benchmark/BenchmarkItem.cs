sealed record BenchmarkItem(
    string Id,
    string Prompt,
    bool ExecutionRequired,
    Dictionary<string, string>? ExecutionFiles = null,
    string[]? ExecutionArguments = null);
