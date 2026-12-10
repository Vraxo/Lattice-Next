using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Reasoning;

public sealed class ObjectiveEvaluator
{
    public ObjectiveEvaluation Evaluate(ObjectiveFormula objective, KnowledgeBase knowledgeBase)
    {
        ArgumentNullException.ThrowIfNull(objective);
        ArgumentNullException.ThrowIfNull(knowledgeBase);

        var candidates = knowledgeBase.Attributes
            .Where(attribute => attribute.IsObjectiveCandidate)
            .Select(attribute => attribute.Subject)
            .Distinct()
            .OrderBy(candidate => candidate.Value, StringComparer.Ordinal)
            .Select(candidate => EvaluateCandidate(objective, candidate, knowledgeBase.Attributes))
            .ToImmutableArray();

        return new ObjectiveEvaluation(candidates)
        {
            PreferenceTradeOffs = ObjectiveRecommendationBuilder.BuildPreferenceTradeOffs(candidates),
            Recommendation = ObjectiveRecommendationBuilder.BuildRecommendation(candidates),
            EvidenceRequests = ObjectiveRecommendationBuilder.BuildEvidenceRequests(objective, candidates)
        };
    }


    private static CandidateAssessment EvaluateCandidate(
        ObjectiveFormula objective,
        SemanticIdentifier candidate,
        IReadOnlyList<KnowledgeAttribute> attributes)
    {
        var conditions = objective.Conditions
            .Select(condition => EvaluateCondition(condition, candidate, attributes))
            .ToImmutableArray();

        return new CandidateAssessment(candidate, conditions)
        {
            Highlights = attributes
                .Where(attribute => attribute.Subject == candidate && attribute.IncludeInSummary)
                .ToImmutableArray()
        };
    }

    private static ObjectiveConditionAssessment EvaluateCondition(
        ObjectiveCondition condition,
        SemanticIdentifier candidate,
        IReadOnlyList<KnowledgeAttribute> attributes)
    {
        if (condition.Operator == ObjectiveConditionOperator.CanFit)
        {
            if (condition.Value is ObjectiveTemporalSequenceValue sequence)
            {
                return ObjectiveTemporalConditionEvaluator.EvaluateTemporalSequence(condition, candidate, sequence, attributes);
            }

            if (condition.Value is ObjectiveTimeWindowValue window)
            {
                return ObjectiveTemporalConditionEvaluator.EvaluateTemporalPlan(condition, candidate, window, attributes);
            }
        }

        if (string.IsNullOrWhiteSpace(condition.TargetAttribute))
        {
            return CreateAssessment(condition, ObjectiveConditionAssessmentStatus.NotApplicable, []);
        }

        var resolution = ObjectiveAttributeValueResolver.ResolveAttributeValue(
            candidate,
            condition.TargetAttribute,
            attributes,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            depth: 0);

        if (condition.Operator == ObjectiveConditionOperator.Desires &&
            condition.Value is ObjectiveTextSetValue desiredPreferences)
        {
            return ObjectiveConditionComparison.EvaluatePreferences(condition, desiredPreferences, resolution);
        }

        if (resolution.Status != ObjectiveConditionAssessmentStatus.Satisfied)
        {
            return CreateAssessment(condition, resolution.Status, resolution.Evidence);
        }

        return CreateAssessment(condition, ObjectiveConditionComparison.Compare(condition, resolution.Value!), resolution.Evidence);
    }




























    internal static ObjectiveConditionAssessment CreateAssessment(
        ObjectiveCondition condition,
        ObjectiveConditionAssessmentStatus status,
        ImmutableArray<KnowledgeAttribute> evidence) =>
        new(condition.Name, condition.Role, status, evidence);
}
