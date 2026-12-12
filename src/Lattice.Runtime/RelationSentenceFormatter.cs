using System.Collections.Immutable;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

using static Lattice.Runtime.SemanticResponseFormatting;
namespace Lattice.Runtime;

/// <summary>
/// Turns relation assertions into display sentences for pairwise relation answers.
/// </summary>
internal static class RelationSentenceFormatter
{
    internal static ImmutableArray<string> FormatRelationAssertions(
        IReadOnlyCollection<SemanticRelationAssertion> assertions,
        SemanticWorldModel model) =>
        assertions.Select(assertion =>
            {
                var relation = model.FindRelation(assertion.Relation);
                var subject = model.FindConcept(assertion.Subject, SemanticConceptKind.Individual);
                var target = model.FindConcept(assertion.Object, SemanticConceptKind.Individual);
                return relation is null || subject is null || target is null
                    ? null
                    : FormatPairwiseRelation(subject, target, relation);
            })
            .Where(sentence => sentence is not null)
            .Select(sentence => sentence!)
            .Distinct(StringComparer.Ordinal)
            .ToImmutableArray();

    private static string FormatPairwiseRelation(
        SemanticConcept subject,
        SemanticConcept target,
        SemanticRelationDefinition relation)
    {
        var subjectIsProperName = IsProperName(subject.Label);
        var targetIsProperName = IsProperName(target.Label);
        var subjectDeterminer = subject.Label.StartsWith("the ", StringComparison.OrdinalIgnoreCase) ||
            subjectIsProperName
            ? EnglishDeterminer.None
            : EnglishDeterminer.Definite;
        var targetDeterminer = target.Label.StartsWith("the ", StringComparison.OrdinalIgnoreCase) ||
            targetIsProperName
            ? EnglishDeterminer.None
            : EnglishDeterminer.Definite;
        var subjectNumber = !subjectIsProperName &&
            subject.Label.EndsWith('s') &&
            subject.Label.Length > 1
                ? EnglishGrammaticalNumber.Plural
                : EnglishGrammaticalNumber.Singular;

        return EnglishSentenceRealizer.Realize(
            new EnglishVerbClause(
                new EnglishNounPhrase(subject.Label, subjectDeterminer, subjectNumber),
                relation.Verb,
                new EnglishNounPhrase(target.Label, targetDeterminer),
                relation.ObjectRole));
    }

    private static bool IsProperName(string value)
    {
        var words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 0 && words.All(word => char.IsUpper(word[0]));
    }
}
