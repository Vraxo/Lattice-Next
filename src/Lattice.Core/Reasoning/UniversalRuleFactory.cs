using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Reasoning;

internal static class UniversalRuleFactory
{
    internal static bool TryCreate(
        SemanticFormula meaning,
        string sourceText,
        KnowledgeSourceKind sourceKind,
        string? sourceId,
        out UniversalRule rule,
        out ImmutableArray<KnowledgeFact> descriptionFacts)
    {
        rule = null!;
        descriptionFacts = ImmutableArray<KnowledgeFact>.Empty;

        if (meaning is not UniversalQuantification universal ||
            universal.Body is not Implication implication ||
            universal.Variable is not { } variable)
        {
            return false;
        }

        if (implication.Conclusion is ExistentialQuantification existentialConclusion)
        {
            if (!UniversalRulePremiseReader.TryGetBoundRulePremises(
                    implication.Premise,
                    variable,
                    out var existentialPositivePremises,
                    out var existentialNegativePremises,
                    out var existentialRelationalPremises,
                    out var existentialNegativeRelationalPremises,
                    out var existentialRelationPremises) ||
                !UniversalRuleConclusionBuilder.TryCreateExistentialConclusion(
                    existentialConclusion,
                    variable,
                    out var existentialRuleConclusion))
            {
                return false;
            }

            rule = new UniversalRule(
                existentialPositivePremises,
                existentialRuleConclusion!.Relation,
                sourceText,
                sourceKind,
                SourceId: sourceId)
            {
                ConclusionPolarity = EvidencePolarity.Positive,
                NegativePremises = existentialNegativePremises,
                RelationalPremises = existentialRelationalPremises,
                NegativeRelationalPremises = existentialNegativeRelationalPremises,
                ExistentialPremises = existentialRelationPremises,
                ExistentialConclusion = existentialRuleConclusion
            };

            return true;
        }

        var ruleConclusion = implication.Conclusion switch
        {
            PredicateApplication predicate => predicate,
            Negation { Formula: PredicateApplication predicate } => predicate,
            _ => null
        };
        var rulePolarity = implication.Conclusion is Negation
            ? EvidencePolarity.Negative
            : EvidencePolarity.Positive;

        if (ruleConclusion is null ||
            !UniversalRulePremiseReader.TryGetBoundRulePremises(
                implication.Premise,
                variable,
                out var premises,
                out var negativePremises,
                out var relationalPremises,
                out var negativeRelationalPremises,
                out var existentialPremises) ||
            !UniversalRuleConclusionBuilder.TryNormalizeUniversalConclusion(
                ruleConclusion,
                variable,
                out var normalizedConclusion,
                out var conclusionDescriptionFacts))
        {
            return false;
        }

        rule = new UniversalRule(
            premises,
            normalizedConclusion,
            sourceText,
            sourceKind,
            SourceId: sourceId)
        {
            ConclusionPolarity = rulePolarity,
            NegativePremises = negativePremises,
            RelationalPremises = relationalPremises,
            NegativeRelationalPremises = negativeRelationalPremises,
            ExistentialPremises = existentialPremises
        };

        descriptionFacts = conclusionDescriptionFacts
            .Select(predicate => new KnowledgeFact(
                predicate,
                sourceText,
                SourceKind: sourceKind,
                SourceId: sourceId))
            .ToImmutableArray();

        return true;
    }
}
