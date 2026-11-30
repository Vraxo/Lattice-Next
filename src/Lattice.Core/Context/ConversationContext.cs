using System.Collections.Immutable;
using Lattice.Core.Semantics;
using Lattice.Core.Tools;

namespace Lattice.Core.Context;

public sealed class ConversationContext
{
    private readonly HashSet<SemanticIdentifier> individuals = [];
    private ImmutableArray<ToolObservation> toolObservations = [];

    public int KnownIndividualCount => individuals.Count;

    public ImmutableArray<ToolObservation> ToolObservations => toolObservations;

    public ToolObservation? LatestToolObservation =>
        toolObservations.IsDefaultOrEmpty ? null : toolObservations[^1];

    public void Observe(SemanticUtterance utterance)
    {
        ArgumentNullException.ThrowIfNull(utterance);

        var meaning = utterance.Meaning is Negation { Formula: PredicateApplication negatedPredicate }
            ? negatedPredicate
            : utterance.Meaning;

        if (meaning is not PredicateApplication predicate ||
            predicate.Arguments.IsDefault)
        {
            return;
        }

        foreach (var argument in predicate.Arguments)
        {
            switch (argument)
            {
                case IndividualTerm individual:
                    individuals.Add(individual.Identifier);
                    break;

                case DescriptiveIndividualTerm description:
                    individuals.Add(description.Identifier);
                    break;
            }
        }
    }

    public void Observe(ToolObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        toolObservations = toolObservations.Add(observation);
    }

    public ReferenceResolutionResult Resolve(SemanticUtterance utterance)
    {
        ArgumentNullException.ThrowIfNull(utterance);

        var isNegated = utterance.Meaning is Negation;
        var meaning = isNegated
            ? ((Negation)utterance.Meaning).Formula
            : utterance.Meaning;

        if (meaning is not PredicateApplication predicate ||
            predicate.Arguments.IsDefault)
        {
            return new ReferenceResolutionResult(
                ReferenceResolutionStatus.NotRequired,
                utterance);
        }

        var referenceIndices = predicate.Arguments
            .Select((argument, index) =>
                argument is UnresolvedReferenceTerm ? index : -1)
            .Where(index => index >= 0)
            .ToArray();

        if (referenceIndices.Length == 0)
        {
            return new ReferenceResolutionResult(
                ReferenceResolutionStatus.NotRequired,
                utterance);
        }

        if (referenceIndices.Length != 1 ||
            predicate.Arguments.Length is < 1 or > 2 ||
            predicate.Arguments
                .Where((_, index) => index != referenceIndices[0])
                .Any(argument =>
                    argument is not IndividualTerm &&
                    argument is not DescriptiveIndividualTerm))
        {
            return new ReferenceResolutionResult(
                ReferenceResolutionStatus.NotRequired,
                utterance);
        }

        if (individuals.Count == 0)
        {
            return new ReferenceResolutionResult(
                ReferenceResolutionStatus.MissingReferent,
                null);
        }

        if (individuals.Count > 1)
        {
            return new ReferenceResolutionResult(
                ReferenceResolutionStatus.AmbiguousReferent,
                null);
        }

        var referent = individuals.Single();
        var resolvedPredicate = predicate with
        {
            Arguments = predicate.Arguments.SetItem(
                referenceIndices[0],
                new IndividualTerm(referent))
        };
        var resolvedUtterance = utterance with
        {
            Meaning = isNegated ? new Negation(resolvedPredicate) : resolvedPredicate,
            ResolvedReferent = referent
        };

        return new ReferenceResolutionResult(
            ReferenceResolutionStatus.Resolved,
            resolvedUtterance);
    }
}
