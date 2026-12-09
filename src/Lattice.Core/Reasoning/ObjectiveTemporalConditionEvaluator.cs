using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Reasoning;

/// <summary>Temporal objective-condition evaluation entry points.</summary>
internal static class ObjectiveTemporalConditionEvaluator
{
    internal static ObjectiveConditionAssessment EvaluateTemporalPlan(
        ObjectiveCondition condition,
        SemanticIdentifier candidate,
        ObjectiveTimeWindowValue window,
        IReadOnlyList<KnowledgeAttribute> attributes)
    {
        if (string.IsNullOrWhiteSpace(condition.TargetAttribute))
        {
            return ObjectiveEvaluator.CreateAssessment(condition, ObjectiveConditionAssessmentStatus.Unknown, []);
        }

        var planResolution = ObjectiveAttributeValueResolver.ResolveAttributeValue(
            candidate,
            condition.TargetAttribute,
            attributes,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            depth: 0);

        if (planResolution.Status != ObjectiveConditionAssessmentStatus.Satisfied)
        {
            return ObjectiveEvaluator.CreateAssessment(condition, planResolution.Status, planResolution.Evidence);
        }

        if (planResolution.Value is not ObjectiveTemporalPlanValue plan)
        {
            return ObjectiveEvaluator.CreateAssessment(condition, ObjectiveConditionAssessmentStatus.Unknown, planResolution.Evidence);
        }

        var sequence = new ObjectiveTemporalSequenceValue(
            window.Start,
            window.End,
            plan.Stages);
        var assessment = EvaluateTemporalSequence(
            condition with { Value = sequence },
            candidate,
            sequence,
            attributes);

        return assessment with
        {
            Evidence = assessment.Evidence.AddRange(planResolution.Evidence)
        };
    }

    internal static ObjectiveConditionAssessment EvaluateTemporalSequence(
        ObjectiveCondition condition,
        SemanticIdentifier candidate,
        ObjectiveTemporalSequenceValue sequence,
        IReadOnlyList<KnowledgeAttribute> attributes)
    {
        if (sequence.Stages.IsDefaultOrEmpty ||
            sequence.Stages.Length > 64 ||
            sequence.EarliestStart >= sequence.LatestEnd ||
            sequence.Stages.Any(stage =>
                stage is null ||
                string.IsNullOrWhiteSpace(stage.DurationAttribute) ||
                (stage.StartTimesAttribute is not null && string.IsNullOrWhiteSpace(stage.StartTimesAttribute)) ||
                (stage.AvailabilityWindowAttribute is not null && string.IsNullOrWhiteSpace(stage.AvailabilityWindowAttribute))))
        {
            return ObjectiveEvaluator.CreateAssessment(condition, ObjectiveConditionAssessmentStatus.Unknown, []);
        }

        var requiredNames = sequence.Stages
            .SelectMany(stage => new[] { stage.DurationAttribute, stage.StartTimesAttribute, stage.AvailabilityWindowAttribute })
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var evidence = ImmutableArray.CreateBuilder<KnowledgeAttribute>();
        var values = new Dictionary<string, ObjectiveConditionValue>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in requiredNames)
        {
            var resolution = ObjectiveAttributeValueResolver.ResolveAttributeValue(
                candidate,
                name,
                attributes,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                depth: 0);
            evidence.AddRange(resolution.Evidence);

            if (resolution.Status != ObjectiveConditionAssessmentStatus.Satisfied)
            {
                return ObjectiveEvaluator.CreateAssessment(condition, resolution.Status, evidence.ToImmutable());
            }

            values.Add(name, resolution.Value!);
        }

        var resolvedEvidence = evidence.ToImmutable();

        foreach (var stage in sequence.Stages)
        {
            if (values[stage.DurationAttribute] is not ObjectiveDurationValue duration || duration.Minutes < 0)
            {
                return ObjectiveEvaluator.CreateAssessment(condition, ObjectiveConditionAssessmentStatus.Unknown, resolvedEvidence);
            }

            if (stage.StartTimesAttribute is not null &&
                values[stage.StartTimesAttribute] is not ObjectiveTimeSetValue)
            {
                return ObjectiveEvaluator.CreateAssessment(condition, ObjectiveConditionAssessmentStatus.Unknown, resolvedEvidence);
            }

            if (stage.AvailabilityWindowAttribute is not null &&
                values[stage.AvailabilityWindowAttribute] is not ObjectiveTimeWindowValue)
            {
                return ObjectiveEvaluator.CreateAssessment(condition, ObjectiveConditionAssessmentStatus.Unknown, resolvedEvidence);
            }
        }

        var fits = ObjectiveTemporalScheduleSolver.TryFindTemporalWitness(
            sequence,
            values,
            out var witness);

        return ObjectiveEvaluator.CreateAssessment(
            condition,
            fits ? ObjectiveConditionAssessmentStatus.Satisfied : ObjectiveConditionAssessmentStatus.Violated,
            resolvedEvidence) with
        {
            TemporalWitness = witness
        };
    }
}
