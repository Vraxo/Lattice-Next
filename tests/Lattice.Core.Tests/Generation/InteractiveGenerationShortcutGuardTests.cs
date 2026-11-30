using System.Text.Json;
using Lattice.Core.Knowledge;
using System.Text.RegularExpressions;
using Xunit;

namespace Lattice.Core.Tests.Generation;

/// <summary>
/// Task identity and solution state belong in acceptance tests, never in production dispatch, facts or
/// generation knowledge. This lexical regression tripwire complements the normal-session behavioral proof;
/// it is not a proof against every possible obfuscated template.
/// </summary>
public sealed class InteractiveGenerationShortcutGuardTests
{
    private static readonly Regex TaskMarker = new(
        @"pong|paddle|ball_[xy]|ball_d[xy]|score[12]|player\s+(one|two)\s+wins",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [Fact]
    public void Production_code_and_knowledge_contain_no_game_route_fact_or_solution_state()
    {
        var root = RepositoryRoot();
        var files = new[] { "src", "knowledge" }
            .SelectMany(directory => Directory.EnumerateFiles(Path.Combine(root, directory), "*", SearchOption.AllDirectories))
            .Where(file => !Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar)
                .Any(part => part is "bin" or "obj"))
            .Where(file => Path.GetExtension(file) is ".cs" or ".json" or ".toon" or ".py" or ".txt" or ".template")
            .ToArray();
        Assert.NotEmpty(files);
        var offenders = new List<string>();
        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(root, file);
            if (ContainsTaskMarker(relative) || ContainsTaskMarker(File.ReadAllText(file)))
            {
                offenders.Add(relative);
                continue;
            }

            if (Path.GetExtension(file) is ".json" or ".toon")
            {
                var json = KnowledgeDocumentDecoder.DecodeToJsonIfNeeded(File.ReadAllText(file));
                using var document = JsonDocument.Parse(json);
                if (JsonTexts(document.RootElement).Any(ContainsTaskMarker))
                {
                    offenders.Add(relative + " (decoded JSON)");
                }
            }
        }
        Assert.True(offenders.Count == 0,
            "Production must contain no game-specific route, fact or stored solution state: " + string.Join(", ", offenders));
    }

    [Theory]
    [InlineData("PongGenerationResponder")]
    [InlineData("program.requirement.pong")]
    [InlineData("plays Pong")]
    [InlineData("paddle1_y = 210")]
    [InlineData("ball_dx = -ball_dx")]
    [InlineData("score2 = score2 + 1")]
    [InlineData("print('player one wins')")]
    public void Guard_detects_representative_routes_facts_and_partial_solutions(string candidate) =>
        Assert.True(ContainsTaskMarker(candidate));

    [Fact]
    public void Guard_inspects_decoded_json_not_only_literal_file_text()
    {
        const string encoded = """{"matchTokens":["\u0050ong"],"program.\u0070ong":"unused"}""";
        Assert.False(ContainsTaskMarker(encoded));
        using var document = JsonDocument.Parse(encoded);
        Assert.Contains(JsonTexts(document.RootElement), ContainsTaskMarker);
    }

    [Theory]
    [InlineData("pygame.display.set_mode({0})")]
    [InlineData("program.requirement.repetition-hook")]
    [InlineData("program.requirement.repetition-cancellation")]
    [InlineData("WhileRequirement")]
    public void Guard_allows_reusable_library_and_programming_knowledge(string candidate) =>
        Assert.False(ContainsTaskMarker(candidate));

    private static bool ContainsTaskMarker(string text) => TaskMarker.IsMatch(text);

    private static IEnumerable<string> JsonTexts(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            yield return element.GetString()!;
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                yield return property.Name;
                foreach (var text in JsonTexts(property.Value))
                {
                    yield return text;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                foreach (var text in JsonTexts(child))
                {
                    yield return text;
                }
            }
        }
    }

    private static string RepositoryRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "knowledge", "languages", "python.core.toon")))
                {
                    return directory.FullName;
                }
            }
        }
        throw new InvalidOperationException("Repository root is required for production-source guards.");
    }
}
