using System.Collections.Immutable;

namespace Lattice.Core.Verification;

/// <summary>
/// Converts validated verifier claims into criterion evidence using their exact criterion ID.
/// Inconclusive claims remain reportable observations but do not influence criterion status.
/// </summary>
public static class AcceptanceCriterionVerificationResultMapper
{
    public const int MaximumResults = 64;
    public const int MaximumFreshnessSeconds = 604800;

    public static bool TryMap(
        ImmutableArray<AcceptanceCriterion> criteria,
        ImmutableArray<AcceptanceCriterionVerificationResult> results,
        DateTimeOffset asOfUtc,
        out ImmutableArray<AcceptanceCriterionEvidence> evidence,
        out string? error)
    {
        evidence = ImmutableArray<AcceptanceCriterionEvidence>.Empty;
        error = null;

        if (criteria.IsDefaultOrEmpty ||
            criteria.Length > AcceptanceCriterionVerificationResultParser.MaximumCriteria ||
            results.IsDefault ||
            results.Length > MaximumResults ||
            asOfUtc == default)
        {
            error = "The criteria, verifier results, or assessment time are invalid.";
            return false;
        }

        if (criteria.Any(item =>
                item is null ||
                string.IsNullOrWhiteSpace(item.Id) ||
                item.Id.Length > 64 ||
                !Enum.IsDefined(item.Kind)) ||
            criteria.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != criteria.Length)
        {
            error = "Acceptance criteria must have unique bounded IDs and supported kinds.";
            return false;
        }

        var criteriaById = criteria.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var identities = new HashSet<(string CriterionId, string ToolId, string ToolCallId)>();
        var mapped = ImmutableArray.CreateBuilder<AcceptanceCriterionEvidence>();

        foreach (var result in results)
        {
            if (result is null ||
                string.IsNullOrWhiteSpace(result.CriterionId) ||
                result.CriterionId.Length > 64 ||
                !criteriaById.TryGetValue(result.CriterionId, out var criterion) ||
                result.CriterionKind != criterion.Kind ||
                !Enum.IsDefined(result.ResultKind) ||
                !VerificationResultCompatibility.IsCompatible(result.ResultKind, criterion.Kind) ||
                !Enum.IsDefined(result.Outcome) ||
                string.IsNullOrWhiteSpace(result.VerifierId) ||
                result.VerifierId.Length > 64 ||
                string.IsNullOrWhiteSpace(result.ToolId) ||
                result.ToolId.Length > 128 ||
                string.IsNullOrWhiteSpace(result.ToolCallId) ||
                result.ToolCallId.Length > 128 ||
                result.ObservedAt == default ||
                result.ObservedAt > asOfUtc ||
                result.FreshUntil <= result.ObservedAt ||
                result.FreshUntil - result.ObservedAt > TimeSpan.FromSeconds(MaximumFreshnessSeconds))
            {
                error = "A verifier result has an unknown criterion, mismatched kind, invalid outcome, missing provenance, or invalid freshness window.";
                return false;
            }

            var identity = (
                result.CriterionId,
                result.ToolId,
                result.ToolCallId);
            if (!identities.Add(identity))
            {
                error = "A tool call reported more than one result for the same criterion.";
                return false;
            }

            var outcome = result.Outcome switch
            {
                VerificationResultOutcome.Satisfied => AcceptanceCriterionEvidenceOutcome.Satisfied,
                VerificationResultOutcome.Failed => AcceptanceCriterionEvidenceOutcome.Failed,
                VerificationResultOutcome.Partial => AcceptanceCriterionEvidenceOutcome.Partial,
                VerificationResultOutcome.Inconclusive => (AcceptanceCriterionEvidenceOutcome?)null,
                _ => null
            };

            if (outcome is null)
            {
                continue;
            }

            mapped.Add(new AcceptanceCriterionEvidence(
                result.CriterionId,
                result.ToolId,
                result.ToolCallId,
                outcome.Value,
                result.ObservedAt,
                result.FreshUntil,
                result.VerifierId,
                result.ResultKind));
        }

        evidence = mapped.ToImmutable();
        return true;
    }
}
