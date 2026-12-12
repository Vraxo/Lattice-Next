using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Verification;

namespace Lattice.Runtime;

/// <summary>
/// Owns the acceptance criteria of one session: validating a criteria request, combining and mapping
/// verifier results, and assembling the evaluation the session reports.
/// </summary>
internal sealed class AcceptanceCriteriaWorkflow
{
    private readonly AcceptanceCriterionEvidenceMapper acceptanceCriterionEvidenceMapper = new();
    private readonly AcceptanceCriteriaEvaluator acceptanceCriteriaEvaluator = new();
    private ImmutableArray<AcceptanceCriterion> acceptanceCriteria = [];
    private ImmutableArray<AcceptanceCriterionEvidenceMapping> acceptanceCriteriaMappings = [];
    private ImmutableArray<AcceptanceCriterionCandidate> acceptanceCriterionCandidates = [];
    private ImmutableArray<AcceptanceCriterionVerificationResult> acceptanceCriterionVerificationResults = [];
    private DateTimeOffset? acceptanceCriteriaConfiguredAtUtc;

    /// <summary>True when a criteria request has been accepted and has not been superseded.</summary>
    internal bool IsConfigured => !acceptanceCriteria.IsDefaultOrEmpty && acceptanceCriteriaConfiguredAtUtc is not null;

    /// <summary>Replaces the active criteria with the request's criteria and mappings.</summary>
    internal void Configure(
        ImmutableArray<AcceptanceCriterion> criteria,
        ImmutableArray<AcceptanceCriterionEvidenceMapping> mappings)
    {
        acceptanceCriteria = criteria;
        acceptanceCriteriaMappings = mappings;
        acceptanceCriterionCandidates = [];
        acceptanceCriterionVerificationResults = [];
        acceptanceCriteriaConfiguredAtUtc = DateTimeOffset.UtcNow;
    }

    /// <summary>Records candidate criteria the request itself already implied.</summary>
    internal void SetCandidates(ImmutableArray<AcceptanceCriterionCandidate> candidates)
    {
        acceptanceCriterionCandidates = candidates;
        acceptanceCriteria = candidates
            .Select(candidate => candidate.Criterion)
            .ToImmutableArray();
        acceptanceCriteriaMappings = [];
        acceptanceCriterionVerificationResults = [];
        acceptanceCriteriaConfiguredAtUtc = acceptanceCriteria.IsDefaultOrEmpty
            ? null
            : DateTimeOffset.UtcNow;
    }

    /// <summary>Combines verifier results with the ones already recorded, or reports why they cannot be.</summary>
    internal bool TryAddVerificationResults(
        ImmutableArray<AcceptanceCriterionVerificationResult> results,
        out string? error)
    {
        error = null;
        if (results.IsDefault ||
            results.IsEmpty ||
            acceptanceCriteria.IsDefaultOrEmpty ||
            acceptanceCriteriaConfiguredAtUtc is null)
        {
            error = "The verifier results or active acceptance criteria are missing.";
            return false;
        }

        if (!AcceptanceCriterionVerificationResultParser.TryCombine(
                acceptanceCriterionVerificationResults,
                results,
                out var combined))
        {
            error = "The verifier results contain duplicate claims.";
            return false;
        }

        if (!AcceptanceCriterionVerificationResultMapper.TryMap(
                acceptanceCriteria,
                combined,
                DateTimeOffset.UtcNow,
                out _,
                out error))
        {
            error ??= "The verifier results cannot be associated with the active criteria.";
            return false;
        }

        acceptanceCriterionVerificationResults = combined;
        return true;
    }

    /// <summary>Validates one criteria request before any of it is recorded.</summary>
    internal static bool TryPrepare(
        LatticeAcceptanceCriteriaRequest request,
        out ImmutableArray<AcceptanceCriterion> criteria,
        out ImmutableArray<AcceptanceCriterionEvidenceMapping> mappings,
        out string? error)
    {
        criteria = [];
        mappings = [];
        error = null;

        if (request.Criteria.IsDefault || request.Mappings.IsDefault)
        {
            error = "Criteria and mappings must both be supplied.";
            return false;
        }

        if (request.Criteria.Length > 64 || request.Mappings.Length > 256)
        {
            error = "The request exceeds the acceptance criteria or mapping limit.";
            return false;
        }

        if (request.Criteria.Any(item =>
                item is null ||
                string.IsNullOrWhiteSpace(item.Id) ||
                item.Id.Length > 64 ||
                string.IsNullOrWhiteSpace(item.Description) ||
                item.Description.Length > 512 ||
                !AcceptanceCriterionKindParser.TryParse(item.Kind, out _)))
        {
            error = "Every criterion needs a bounded ID and description.";
            return false;
        }

        var criterionIds = request.Criteria
            .Select(item => item.Id)
            .ToHashSet(StringComparer.Ordinal);

        if (criterionIds.Count != request.Criteria.Length)
        {
            error = "Criterion IDs must be unique.";
            return false;
        }

        var coreMappings = ImmutableArray.CreateBuilder<AcceptanceCriterionEvidenceMapping>();

        foreach (var mapping in request.Mappings)
        {
            if (mapping is null ||
                string.IsNullOrWhiteSpace(mapping.CriterionId) ||
                !criterionIds.Contains(mapping.CriterionId) ||
                string.IsNullOrWhiteSpace(mapping.ToolId) ||
                mapping.ToolId.Length > 128 ||
                string.IsNullOrWhiteSpace(mapping.AttributeName) ||
                mapping.AttributeName.Length > 64 ||
                mapping.SatisfiedValue is null ||
                mapping.FailedValue is null ||
                !mapping.SatisfiedValue.TryGetValue(out var satisfiedValue) ||
                !mapping.FailedValue.TryGetValue(out var failedValue) ||
                Equals(satisfiedValue, failedValue))
            {
                error = "Every mapping must reference a known criterion and define distinct supported values.";
                return false;
            }

            object? partialValue = null;
            if (mapping.PartialValue is not null &&
                (!mapping.PartialValue.TryGetValue(out partialValue) ||
                 Equals(partialValue, satisfiedValue) ||
                 Equals(partialValue, failedValue)))
            {
                error = "Partial values must be supported and distinct from satisfied and failed values.";
                return false;
            }

            coreMappings.Add(new AcceptanceCriterionEvidenceMapping(
                mapping.CriterionId,
                mapping.ToolId,
                mapping.AttributeName,
                satisfiedValue!,
                failedValue!,
                partialValue));
        }

        criteria = request.Criteria
            .Select(item =>
            {
                AcceptanceCriterionKindParser.TryParse(item.Kind, out var kind);
                return new AcceptanceCriterion(item.Id, item.Description, item.IsRequired, kind);
            })
            .ToImmutableArray();
        mappings = coreMappings.ToImmutable();
        return true;
    }

    /// <summary>Evaluates the active criteria against the observations and verifier evidence.</summary>
    internal LatticeAcceptanceCriteriaEvaluation? Evaluate(
        ToolObservationSemanticEvidenceRegistrar observations)
    {
        var now = DateTimeOffset.UtcNow;
        if (acceptanceCriteria.IsDefaultOrEmpty ||
            acceptanceCriteriaConfiguredAtUtc is not { } configuredAtUtc)
        {
            return null;
        }

        var retrieved = observations.GetCurrentAll()
            .Where(item => item.RetrievedAt >= configuredAtUtc)
            .ToImmutableArray();
        var mappedEvidence = acceptanceCriterionEvidenceMapper.Map(
            acceptanceCriteria,
            acceptanceCriteriaMappings,
            retrieved,
            now);
        AcceptanceCriterionVerificationResultMapper.TryMap(
            acceptanceCriteria,
            acceptanceCriterionVerificationResults,
            now,
            out var verifierEvidence,
            out _);
        var evidence = mappedEvidence.AddRange(verifierEvidence);
        var evaluation = acceptanceCriteriaEvaluator.Evaluate(
            acceptanceCriteria,
            evidence,
            now);

        var candidatesByCriterionId = acceptanceCriterionCandidates
            .ToDictionary(item => item.Criterion.Id, StringComparer.Ordinal);

        return new LatticeAcceptanceCriteriaEvaluation(
            evaluation.GoalStatus.ToString(),
            evaluation.Criteria.Select(item =>
            {
                candidatesByCriterionId.TryGetValue(item.Criterion.Id, out var candidate);
                return new LatticeAcceptanceCriterionAssessment(
                    item.Criterion.Id,
                    item.Criterion.Description,
                    item.Criterion.IsRequired,
                    item.Status.ToString(),
                    item.Evidence.Select(source => new LatticeAcceptanceCriterionEvidence(
                        source.ToolId,
                        source.ToolCallId,
                        source.Outcome.ToString(),
                        source.ObservedAt,
                        source.FreshUntil,
                        source.VerifierId,
                        source.ResultKind?.ToString()))
                        .ToImmutableArray(),
                    candidate?.SourceConceptId,
                    candidate?.SourceRelation,
                    candidate?.SourceRequirementPath,
                    candidate?.SourceRequirementType,
                    AcceptanceCriterionKindParser.ToContractValue(item.Criterion.Kind));
            }).ToImmutableArray())
        {
            VerificationResults = acceptanceCriterionVerificationResults
                .Select(result => new LatticeAcceptanceCriterionVerificationResult(
                    result.CriterionId,
                    result.VerifierId,
                    result.ResultKind.ToString(),
                    result.Outcome.ToString(),
                    result.ToolId,
                    result.ToolCallId,
                    result.ObservedAt,
                    result.FreshUntil,
                    AcceptanceCriterionKindParser.ToContractValue(result.CriterionKind)))
                .ToImmutableArray()
        };
    }
}
