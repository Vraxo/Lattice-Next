using System.Collections.Immutable;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

internal static class ConceptPhraseFormatter
{
    internal static string GetSubjectName(
        SemanticTerm subject,
        ImmutableArray<ProofNode> facts) =>
        subject switch
        {
            IndividualTerm individual => DisplayIdentifier(individual.Identifier.Value),
            AnonymousIndividualTerm => DescribeIndividual(subject, facts),
            _ => "thing"
        };

    private static string DescribeIndividual(
        SemanticTerm individual,
        ImmutableArray<ProofNode> facts)
    {
        var descriptor = facts
            .Where(fact =>
                fact.Polarity == EvidencePolarity.Positive &&
                fact.Predicate.Arguments.Length == 1 &&
                fact.Predicate.Arguments[0] == individual)
            .Select(fact => fact.Predicate.Predicate.Value)
            .Order(StringComparer.Ordinal)
            .FirstOrDefault();

        return descriptor is null
            ? "instance"
            : DisplayIdentifier(descriptor);
    }

    internal static string GetConceptKey(SemanticTerm subject) =>
        subject switch
        {
            IndividualTerm individual => individual.Identifier.Value,
            AnonymousIndividualTerm anonymous => anonymous.Identity.Value,
            _ => subject.ToString() ?? string.Empty
        };

    internal static bool IsConceptIdentity(
        PredicateApplication predicate,
        SemanticTerm subject) =>
        predicate.Arguments.Length == 1 &&
        predicate.Arguments[0] == subject &&
        subject is IndividualTerm individual &&
        string.Equals(
            predicate.Predicate.Value,
            individual.Identifier.Value,
            StringComparison.OrdinalIgnoreCase);

    internal static string Indefinite(string phrase)
    {
        var trimmed = phrase.Trim();
        if (trimmed.Length == 0)
        {
            return trimmed;
        }

        var article = "aeiou".Contains(char.ToLowerInvariant(trimmed[0])) ? "an" : "a";
        return $"{article} {trimmed}";
    }

    internal static string Capitalize(string value) =>
        value.Length == 0
            ? value
            : char.ToUpperInvariant(value[0]) + value[1..];

    internal static string DisplayIdentifier(string identifier) =>
        identifier.Replace('-', ' ');

    internal static string? DescribeConditions(
        ImmutableArray<PredicateApplication> conditions)
    {
        if (conditions.IsDefaultOrEmpty)
        {
            return null;
        }

        var labels = conditions
            .Select(condition => DisplayIdentifier(condition.Predicate.Value))
            .ToArray();
        var head = labels[^1];
        var modifiers = labels.Take(labels.Length - 1);
        return string.Join(" ", modifiers.Append(head));
    }
}
