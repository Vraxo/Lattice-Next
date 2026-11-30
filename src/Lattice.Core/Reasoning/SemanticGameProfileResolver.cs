using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace Lattice.Core.Reasoning;

/// <summary>
/// A game individual and the semantic facts reachable from it. The profile contains domain assertions and
/// typed configuration only; it has no generation recipe or source representation.
/// </summary>
public sealed record SemanticGameProfile(
    SemanticConcept Game,
    ImmutableArray<SemanticRelationAssertion> Relations,
    ImmutableArray<SemanticDataAssertion> Configuration)
{
    public ImmutableArray<SemanticLexeme> Lexemes { get; init; } = ImmutableArray<SemanticLexeme>.Empty;

    public ImmutableArray<SemanticRelationAssertion> GetRelations(string relation) =>
        Relations.Where(assertion => assertion.Relation == SemanticWorldModel.Normalize(relation)).ToImmutableArray();

    public ImmutableArray<SemanticDataAssertion> GetConfiguration(string property) =>
        Configuration.Where(assertion => assertion.Property == SemanticWorldModel.Normalize(property)).ToImmutableArray();
}

/// <summary>Resolves game names or declared descriptive lexemes without game-name dispatch.</summary>
public static class SemanticGameProfileResolver
{
    public static bool TryResolve(
        SemanticWorldModel model,
        SemanticWorldModelReasoner reasoner,
        string? request,
        out SemanticGameProfile? profile)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(reasoner);
        profile = null;
        if (string.IsNullOrWhiteSpace(request))
        {
            return false;
        }

        var candidates = model.Concepts
            .Where(concept => concept.Kind == SemanticConceptKind.Individual &&
                reasoner.IsInstanceOf(concept.Id, "game"))
            .Where(concept => MatchesGameLexeme(model, concept.Id, request))
            .ToArray();
        if (candidates.Length != 1)
        {
            return false;
        }

        var game = candidates[0];
        var assertions = ImmutableArray.CreateBuilder<SemanticRelationAssertion>();
        var configuration = ImmutableArray.CreateBuilder<SemanticDataAssertion>();
        var pending = new Queue<string>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        pending.Enqueue(game.Id);
        while (pending.TryDequeue(out var subject))
        {
            if (!visited.Add(subject))
            {
                continue;
            }

            foreach (var assertion in model.GetDataAssertions(subject))
            {
                configuration.Add(assertion);
            }

            foreach (var assertion in reasoner.GetRelations(subject))
            {
                assertions.Add(assertion);
                if (model.FindConcept(assertion.Object, SemanticConceptKind.Individual) is not null)
                {
                    pending.Enqueue(assertion.Object);
                }
            }
        }

        profile = new SemanticGameProfile(game, assertions.ToImmutable(), configuration.ToImmutable())
        {
            Lexemes = model.Lexemes
                .Where(lexeme => visited.Contains(lexeme.Concept))
                .ToImmutableArray()
        };
        return true;
    }

    private static bool MatchesGameLexeme(SemanticWorldModel model, string gameId, string request)
    {
        var game = model.FindConcept(gameId, SemanticConceptKind.Individual);
        if (game is null)
        {
            return false;
        }

        if (ContainsPhrase(request, game.Id) || ContainsPhrase(request, game.Label))
        {
            return true;
        }

        return model.Lexemes
            .Where(lexeme => lexeme.Concept == gameId)
            .Any(lexeme => ContainsPhrase(request, lexeme.Form));
    }

    private static bool ContainsPhrase(string text, string phrase)
    {
        if (string.IsNullOrWhiteSpace(phrase))
        {
            return false;
        }

        var pattern = "(?<![\\p{L}\\p{N}_])" + Regex.Escape(phrase.Trim()) + "(?![\\p{L}\\p{N}_])";
        return Regex.IsMatch(text, pattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
