sealed record TaskResult(
    string Id,
    string StageId,
    string Prompt,
    string Status,
    string? Response,
    string? GeneratedCode,
    bool? SyntaxValid,
    int? ExecutionExitCode,
    string? ExecutionOutput);
