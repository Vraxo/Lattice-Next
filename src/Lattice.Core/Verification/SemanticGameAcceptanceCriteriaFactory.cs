using System.Collections.Immutable;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Verification;

/// <summary>Derives behavioral criterion candidates from explicitly typed game-domain facts.</summary>
public static class SemanticGameAcceptanceCriteriaFactory
{
    private static readonly (string Type, string Category, AcceptanceCriterionKind Kind)[] RuleTypes =
    [
        ("movement-rule", "movement", AcceptanceCriterionKind.Movement),
        ("collision-rule", "collision", AcceptanceCriterionKind.Collision),
        ("scoring-rule", "scoring", AcceptanceCriterionKind.Scoring)
    ];

    public static ImmutableArray<AcceptanceCriterionCandidate> Create(SemanticGameProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var candidates = ImmutableArray.CreateBuilder<AcceptanceCriterionCandidate>();
        foreach (var assertion in profile.GetRelations("game-has-rule"))
        {
            foreach (var (type, category, kind) in RuleTypes)
            {
                if (profile.Relations.Any(item =>
                    item.Subject == assertion.Object &&
                    item.Relation == "instance-of" &&
                    item.Object == type))
                {
                    candidates.Add(CreateCandidate(
                        assertion.Object,
                        category,
                        "game-has-rule",
                        $"The game supports {GetLabel(profile, assertion.Object)}.",
                        kind));
                    break;
                }
            }
        }

        foreach (var assertion in profile.GetRelations("game-has-winning-condition"))
        {
            if (profile.Relations.Any(item =>
                item.Subject == assertion.Object &&
                item.Relation == "instance-of" &&
                item.Object == "winning-condition"))
            {
                candidates.Add(CreateCandidate(
                    assertion.Object,
                    "winning",
                    "game-has-winning-condition",
                    $"The game ends according to its declared winning condition: {GetLabel(profile, assertion.Object)}.",
                    AcceptanceCriterionKind.WinningCondition));
            }
        }

        return candidates
            .DistinctBy(item => item.Criterion.Id, StringComparer.Ordinal)
            .ToImmutableArray();
    }

    private static AcceptanceCriterionCandidate CreateCandidate(
        string sourceConceptId,
        string category,
        string sourceRelation,
        string description,
        AcceptanceCriterionKind kind)
    {
        var id = $"game-{category}-{CreateIdentifierPart(sourceConceptId)}";
        return new AcceptanceCriterionCandidate(
            new AcceptanceCriterion(id, description, Kind: kind),
            sourceConceptId,
            sourceRelation);
    }

    private static string GetLabel(SemanticGameProfile profile, string conceptId)
    {
        var lexeme = profile.Lexemes.FirstOrDefault(item => item.Concept == conceptId);
        return lexeme?.Form ?? conceptId.Replace('-', ' ');
    }

    private static string CreateIdentifierPart(string value)
    {
        var characters = value
            .ToLowerInvariant()
            .Select(character => char.IsAsciiLetterOrDigit(character) ? character : '-')
            .ToArray();
        var identifier = new string(characters).Trim('-');
        return identifier.Length <= 48 ? identifier : identifier[..48];
    }
}
