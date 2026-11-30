using System.Text.Json;
using System.Text.RegularExpressions;
using Lattice.Core.Knowledge;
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

    // Domain knowledge is allowed to name games and state semantic facts about them. It is not an
    // implementation store: reject task-keyed routes, executable source fragments, and recipe-shaped
    // program sequences independently of legitimate game vocabulary.
    private static readonly Regex KnowledgeShortcutMarker = new(
        @"\b(?:PongGenerationResponder|program\.requirement\.pong)\b|" +
        @"^\s*(?:import\s+pygame|from\s+pygame\s+import|pygame(?:\.\w+)+\s*\(|(?:ball_[xy]|ball_d[xy]|score[12]|paddle[12]_y)\s*=\s*[^,\s]+)|" +
        @"^\s*(?:pong|game)[-_ ](?:implementation|program|recipe)[-_ ](?:steps|sequence)\s*:",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant);

    [Fact]
    public void Production_and_knowledge_contain_no_task_specific_implementation_shortcuts()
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
            var text = File.ReadAllText(file);
            var isKnowledge = relative.StartsWith("knowledge" + Path.DirectorySeparatorChar, StringComparison.Ordinal);
            var isDomainKnowledge = relative.StartsWith(
                Path.Combine("knowledge", "domains") + Path.DirectorySeparatorChar,
                StringComparison.Ordinal);
            if (!isKnowledge && (ContainsTaskMarker(relative) || ContainsTaskMarker(text)))
            {
                offenders.Add(relative);
                continue;
            }

            if (isKnowledge && (Path.GetExtension(file) is ".json" or ".toon"))
            {
                var json = KnowledgeDocumentDecoder.DecodeToJsonIfNeeded(text);
                using var document = JsonDocument.Parse(json);
                var containsForbiddenKnowledge = isDomainKnowledge
                    ? JsonTexts(document.RootElement).Any(ContainsKnowledgeShortcut)
                    : JsonTexts(document.RootElement).Any(ContainsTaskMarker);
                if (containsForbiddenKnowledge || (isDomainKnowledge && ContainsKnowledgeShortcut(text)))
                {
                    offenders.Add(relative + " (decoded JSON)");
                }
            }
            else if (isDomainKnowledge && ContainsKnowledgeShortcut(text))
            {
                offenders.Add(relative);
            }
            else if (isKnowledge && ContainsTaskMarker(text))
            {
                offenders.Add(relative);
            }
        }
        Assert.True(offenders.Count == 0,
            "Production source contains task-specific markers or domain knowledge contains implementation shortcuts: " +
            string.Join(", ", offenders));
    }

    [Theory]
    [InlineData("PongGenerationResponder")]
    [InlineData("program.requirement.pong")]
    [InlineData("plays Pong")]
    [InlineData("paddle1_y = 210")]
    [InlineData("ball_dx = -ball_dx")]
    [InlineData("score2 = score2 + 1")]
    [InlineData("print('player one wins')")]
    public void Production_guard_detects_task_identity_and_solution_markers(string candidate) =>
        Assert.True(ContainsTaskMarker(candidate));

    [Theory]
    [InlineData("pong,instance-of,game")]
    [InlineData("game-has-player,pong,left-player\nball,instance-of,game-entity")]
    [InlineData("pong-has-winning-score,11\npaddle-has-control,left-paddle,up-key")]
    public void Knowledge_guard_allows_game_vocabulary_and_semantic_facts(string candidate) =>
        Assert.False(ContainsKnowledgeShortcut(candidate));

    [Theory]
    [InlineData("PongGenerationResponder")]
    [InlineData("program.requirement.pong")]
    [InlineData("import pygame\npygame.init()")]
    [InlineData("ball_dx = -ball_dx")]
    [InlineData("game-implementation-steps: initialize-window -> move-ball -> detect-collision")]
    public void Knowledge_guard_rejects_routes_source_and_program_shaped_recipes(string candidate) =>
        Assert.True(ContainsKnowledgeShortcut(candidate));

    [Fact]
    public void Knowledge_guard_allows_decoded_json_domain_facts()
    {
        const string encoded = """{"subject":"\u0050ong","relation":"instance-of","object":"game"}""";
        using var document = JsonDocument.Parse(encoded);
        Assert.DoesNotContain(JsonTexts(document.RootElement), ContainsKnowledgeShortcut);
    }

    [Fact]
    public void Knowledge_guard_inspects_decoded_json_not_only_literal_file_text()
    {
        const string encoded = """{"matchTokens":["\u0050ong"],"program.requirement.\u0070ong":"unused"}""";
        Assert.False(ContainsKnowledgeShortcut(encoded));
        using var document = JsonDocument.Parse(encoded);
        Assert.Contains(JsonTexts(document.RootElement), ContainsKnowledgeShortcut);
    }

    [Theory]
    [InlineData("pygame.display.set_mode({0})")]
    [InlineData("program.requirement.repetition-hook")]
    [InlineData("program.requirement.repetition-cancellation")]
    [InlineData("WhileRequirement")]
    public void Guard_allows_reusable_library_and_programming_knowledge(string candidate) =>
        Assert.False(ContainsTaskMarker(candidate));

    private static bool ContainsTaskMarker(string text) => TaskMarker.IsMatch(text);

    private static bool ContainsKnowledgeShortcut(string text) => KnowledgeShortcutMarker.IsMatch(text);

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
