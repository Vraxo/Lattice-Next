using System.Text.Json;
using Lattice.Client;
using Lattice.Runtime;

const string benchmarkPath = "evaluation/benchmarks/coding-benchmark-v1.json";
var outputDirectory = Path.Combine("artifacts");
Directory.CreateDirectory(outputDirectory);

if (!File.Exists(benchmarkPath))
{
    Console.Error.WriteLine($"Benchmark definition not found: {benchmarkPath}");
    return 2;
}

var benchmark = JsonSerializer.Deserialize<BenchmarkDefinition>(
    await File.ReadAllTextAsync(benchmarkPath),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

if (benchmark is null)
{
    Console.Error.WriteLine("Benchmark definition could not be read.");
    return 2;
}

var tasks = benchmark.Stages
    .Where(stage => stage.Id is "python-fundamentals" or "compositional-python")
    .SelectMany(stage => stage.Items.Select(item => new BenchmarkTask(
        stage.Id,
        stage.Name,
        item.Id,
        item.Prompt,
        item.ExecutionRequired,
        item.ExecutionFiles,
        item.ExecutionArguments)))
    .ToArray();

var results = new List<TaskResult>(tasks.Length);
var client = new LatticeRuntimeClient();

foreach (var task in tasks)
{
    var result = await BenchmarkTaskEvaluator.EvaluateAsync(client, task);
    results.Add(result);
    Console.WriteLine($"[{result.Status}] {task.Id}");
}

var report = new BenchmarkReport(
    benchmark.Id,
    DateTimeOffset.UtcNow,
    tasks.Length,
    results.Count(result => result.GeneratedCode is not null),
    results.Count(result => result.SyntaxValid == true),
    results.Count(result => result.ExecutionExitCode == 0),
    "Generation, syntax, and smoke-execution evidence only. No semantic score is assigned; tasks needing input fixtures or human review remain unscored.",
    results);

var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
await File.WriteAllTextAsync(
    Path.Combine(outputDirectory, "coding-benchmark-python-results.json"),
    JsonSerializer.Serialize(report, jsonOptions));
await File.WriteAllTextAsync(
    Path.Combine(outputDirectory, "coding-benchmark-python-results.md"),
    BenchmarkReportFormatter.BuildMarkdown(report));

Console.WriteLine();
Console.WriteLine($"Python tasks: {report.TaskCount}");
Console.WriteLine($"Code generated: {report.GeneratedCount}/{report.TaskCount}");
Console.WriteLine($"Syntax valid: {report.SyntaxValidCount}/{report.TaskCount}");
Console.WriteLine($"Smoke executed: {report.ExecutionSucceededCount}/{report.TaskCount}");
Console.WriteLine("Semantic score: not assigned");
Console.WriteLine("Reports: artifacts/coding-benchmark-python-results.{json,md}");
return 0;
