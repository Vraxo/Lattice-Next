sealed record BenchmarkReport(
    string BenchmarkId,
    DateTimeOffset EvaluatedAt,
    int TaskCount,
    int GeneratedCount,
    int SyntaxValidCount,
    int ExecutionSucceededCount,
    string ScoringNote,
    IReadOnlyList<TaskResult> Results);
