using System.Collections.Immutable;
using Lattice.Core.Reasoning;
using Lattice.Core.Tools;

namespace Lattice.Core.Verification;

/// <summary>
/// Maps explicitly configured tool observations to acceptance criteria using exact typed values.
/// </summary>
public sealed class AcceptanceCriterionEvidenceMapper
{
    public ImmutableArray<AcceptanceCriterionEvidence> Map(
        IEnumerable<AcceptanceCriterion> criteria,
        IEnumerable<AcceptanceCriterionEvidenceMapping> mappings,
        IEnumerable<ToolObservationSemanticEvidence> observations,
        DateTimeOffset asOfUtc)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(mappings);
        ArgumentNullException.ThrowIfNull(observations);

        var criterionList = criteria.ToImmutableArray();
        var mappingList = mappings.ToImmutableArray();
        var observationList = observations.ToImmutableArray();
        var criterionIds = criterionList.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);

        if (criterionList.Any(item =>
                string.IsNullOrWhiteSpace(item.Id) ||
                string.IsNullOrWhiteSpace(item.Description)) ||
            criterionIds.Count != criterionList.Length)
        {
            throw new ArgumentException("Criteria must have unique IDs and non-empty descriptions.", nameof(criteria));
        }

        if (mappingList.Any(mapping =>
                string.IsNullOrWhiteSpace(mapping.CriterionId) ||
                !criterionIds.Contains(mapping.CriterionId) ||
                string.IsNullOrWhiteSpace(mapping.ToolId) ||
                string.IsNullOrWhiteSpace(mapping.AttributeName) ||
                !IsSupportedValue(mapping.SatisfiedValue) ||
                !IsSupportedValue(mapping.FailedValue) ||
                mapping.PartialValue is not null && !IsSupportedValue(mapping.PartialValue) ||
                Equals(mapping.SatisfiedValue, mapping.FailedValue) ||
                mapping.PartialValue is not null &&
                (Equals(mapping.PartialValue, mapping.SatisfiedValue) ||
                 Equals(mapping.PartialValue, mapping.FailedValue))))
        {
            throw new ArgumentException(
                "Each mapping must reference a known criterion and define distinct supported outcome values.",
                nameof(mappings));
        }

        var result = ImmutableArray.CreateBuilder<AcceptanceCriterionEvidence>();

        foreach (var observation in observationList)
        {
            if (observation is null ||
                observation.Source is null ||
                observation.Source.Kind != KnowledgeSourceKind.ExternalObservation ||
                string.IsNullOrWhiteSpace(observation.ToolId) ||
                string.IsNullOrWhiteSpace(observation.ToolCallId) ||
                observation.RetrievedAt == default ||
                observation.RetrievedAt > asOfUtc ||
                observation.FreshUntil <= asOfUtc ||
                observation.FreshUntil <= observation.RetrievedAt)
            {
                continue;
            }

            foreach (var mapping in mappingList)
            {
                if (!string.Equals(mapping.ToolId, observation.ToolId, StringComparison.Ordinal) ||
                    !string.Equals(mapping.AttributeName, observation.AttributeName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                AcceptanceCriterionEvidenceOutcome? outcome = Equals(observation.Value, mapping.SatisfiedValue)
                    ? AcceptanceCriterionEvidenceOutcome.Satisfied
                    : Equals(observation.Value, mapping.FailedValue)
                        ? AcceptanceCriterionEvidenceOutcome.Failed
                        : mapping.PartialValue is not null && Equals(observation.Value, mapping.PartialValue)
                            ? AcceptanceCriterionEvidenceOutcome.Partial
                            : null;

                if (outcome.HasValue)
                {
                    result.Add(new AcceptanceCriterionEvidence(
                        mapping.CriterionId,
                        observation.ToolId,
                        observation.ToolCallId,
                        outcome.Value,
                        observation.RetrievedAt,
                        observation.FreshUntil));
                }
            }
        }

        return result.ToImmutable();
    }

    private static bool IsSupportedValue(object? value) =>
        value is string or decimal or bool;
}
