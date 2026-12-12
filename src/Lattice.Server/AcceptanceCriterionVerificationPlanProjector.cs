using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Tools;
using Lattice.Core.Verification;

namespace Lattice.Server;

/// <summary>
/// Projects the current criteria assessment into a deterministic list of checks that discovered tools are
/// actually declared and globally compatible to perform. It never schedules or invokes a tool.
/// </summary>
internal static class AcceptanceCriterionVerificationPlanProjector
{
    internal static LatticeAcceptanceCriteriaEvaluation Project(
        LatticeAcceptanceCriteriaEvaluation evaluation,
        IEnumerable<ToolDescriptor> descriptors)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        ArgumentNullException.ThrowIfNull(descriptors);

        var toolDescriptors = descriptors
            .OrderBy(descriptor => descriptor.Id, StringComparer.Ordinal)
            .ToArray();
        var outstanding = evaluation.Criteria
            .Where(criterion => criterion.IsRequired && !string.Equals(
                criterion.Status, nameof(AcceptanceCriterionStatus.Satisfied), StringComparison.Ordinal))
            .Select(criterion => CreateOutstanding(criterion, evaluation.VerificationResults, toolDescriptors))
            .ToImmutableArray();

        return evaluation with
        {
            OutstandingCriteria = outstanding,
            VerificationStopReason = GetStopReason(evaluation.Criteria, outstanding)
        };
    }

    private static LatticeAcceptanceCriterionOutstanding CreateOutstanding(
        LatticeAcceptanceCriterionAssessment criterion,
        ImmutableArray<LatticeAcceptanceCriterionVerificationResult> verificationResults,
        ToolDescriptor[] descriptors)
    {
        var evidenceGap = GetEvidenceGap(criterion, verificationResults);
        var availableVerifiers = GetAvailableVerifiers(criterion, descriptors);
        return new LatticeAcceptanceCriterionOutstanding(
            criterion.Id,
            criterion.Kind,
            criterion.Status,
            evidenceGap,
            availableVerifiers);
    }

    private static ImmutableArray<LatticeAcceptanceCriterionVerificationOption> GetAvailableVerifiers(
        LatticeAcceptanceCriterionAssessment criterion,
        ToolDescriptor[] descriptors)
    {
        if (criterion.Status is not (
            nameof(AcceptanceCriterionStatus.Unverified) or
            nameof(AcceptanceCriterionStatus.Stale) or
            nameof(AcceptanceCriterionStatus.PartiallySatisfied)) ||
            !AcceptanceCriterionKindParser.TryParse(criterion.Kind, out var criterionKind))
        {
            return ImmutableArray<LatticeAcceptanceCriterionVerificationOption>.Empty;
        }

        return descriptors
            .Where(descriptor => !descriptor.VerificationCapabilities.IsDefaultOrEmpty)
            .SelectMany(descriptor => descriptor.VerificationCapabilities
                .Where(capability =>
                    Enum.IsDefined(capability.ResultKind) &&
                    !capability.CriterionKinds.IsDefaultOrEmpty &&
                    capability.CriterionKinds.Contains(criterionKind) &&
                    VerificationResultCompatibility.IsCompatible(capability.ResultKind, criterionKind))
                .Select(capability => new LatticeAcceptanceCriterionVerificationOption(
                    descriptor.Id,
                    descriptor.Name,
                    capability.Id,
                    capability.ResultKind.ToString(),
                    capability.CriterionIdProperty,
                    capability.OutcomeProperty,
                    capability.FreshnessSeconds,
                    descriptor.RequiredPermissions.ToString())))
            .DistinctBy(option => (option.ToolId, option.VerifierId))
            .OrderBy(option => option.ToolId, StringComparer.Ordinal)
            .ThenBy(option => option.VerifierId, StringComparer.Ordinal)
            .ToImmutableArray();
    }

    private static string GetEvidenceGap(
        LatticeAcceptanceCriterionAssessment criterion,
        ImmutableArray<LatticeAcceptanceCriterionVerificationResult> verificationResults)
    {
        if (string.Equals(criterion.Status, nameof(AcceptanceCriterionStatus.Unverified), StringComparison.Ordinal) &&
            verificationResults.Any(result =>
                string.Equals(result.CriterionId, criterion.Id, StringComparison.Ordinal) &&
                string.Equals(result.Outcome, nameof(VerificationResultOutcome.Inconclusive), StringComparison.Ordinal)))
        {
            return "InconclusiveEvidence";
        }

        return criterion.Status switch
        {
            nameof(AcceptanceCriterionStatus.Unverified) => criterion.Evidence.IsDefaultOrEmpty
                ? "NoEvidence"
                : "NoFreshEvidence",
            nameof(AcceptanceCriterionStatus.Stale) => "StaleEvidence",
            nameof(AcceptanceCriterionStatus.PartiallySatisfied) => "PartialEvidence",
            nameof(AcceptanceCriterionStatus.Conflicting) => "ConflictingEvidence",
            nameof(AcceptanceCriterionStatus.Failed) => "FailedEvidence",
            _ => "UnsupportedCriterionState"
        };
    }

    private static string GetStopReason(
        ImmutableArray<LatticeAcceptanceCriterionAssessment> criteria,
        ImmutableArray<LatticeAcceptanceCriterionOutstanding> outstanding)
    {
        var required = criteria.Where(criterion => criterion.IsRequired).ToArray();
        if (required.Length == 0)
        {
            return "NoRequiredCriteria";
        }

        if (required.Any(criterion =>
                string.Equals(criterion.Status, nameof(AcceptanceCriterionStatus.Failed), StringComparison.Ordinal)))
        {
            return "RequiredCriterionFailed";
        }

        if (required.Any(criterion =>
                string.Equals(criterion.Status, nameof(AcceptanceCriterionStatus.Conflicting), StringComparison.Ordinal)))
        {
            return "ConflictingEvidence";
        }

        if (outstanding.IsDefaultOrEmpty)
        {
            return "AllRequiredCriteriaSatisfied";
        }

        return outstanding.Any(criterion => !criterion.AvailableVerifiers.IsDefaultOrEmpty)
            ? "VerificationRequired"
            : "NoCompatibleVerifier";
    }
}
