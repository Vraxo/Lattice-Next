using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lattice.Core.Tools;

namespace Lattice.Core.Verification;

/// <summary>
/// Validates verifier claims against explicit tool-manifest capabilities and the active criteria.
/// It does not apply the claim to the criteria evaluator.
/// </summary>
public static class AcceptanceCriterionVerificationResultParser
{
    public const int MaximumContentLength = 24_576;
    public const int MaximumCapabilities = 8;
    public const int MaximumCriteria = 64;
    public const int MaximumResultsPerConversation = 64;

    public static bool TryCreate(
        ToolObservation? observation,
        ToolDescriptor? descriptor,
        IEnumerable<AcceptanceCriterion> criteria,
        DateTimeOffset observedAtUtc,
        DateTimeOffset asOfUtc,
        out ImmutableArray<AcceptanceCriterionVerificationResult> results)
    {
        results = ImmutableArray<AcceptanceCriterionVerificationResult>.Empty;

        if (observation is null ||
            descriptor is null ||
            criteria is null ||
            string.IsNullOrWhiteSpace(observation.ToolId) ||
            !string.Equals(observation.ToolId, descriptor.Id, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(observation.ToolCallId) ||
            observation.ToolCallId.Length > 128 ||
            !string.Equals(observation.FunctionName, descriptor.Id, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(observation.Content) ||
            observation.Content.Length > MaximumContentLength ||
            observedAtUtc == default ||
            observedAtUtc > asOfUtc ||
            descriptor.VerificationCapabilities.IsDefaultOrEmpty ||
            descriptor.VerificationCapabilities.Length > MaximumCapabilities)
        {
            return false;
        }

        var criterionList = criteria.ToImmutableArray();
        if (criterionList.IsDefaultOrEmpty ||
            criterionList.Length > MaximumCriteria ||
            criterionList.Any(item =>
                item is null ||
                string.IsNullOrWhiteSpace(item.Id) ||
                item.Id.Length > 64 ||
                !Enum.IsDefined(item.Kind)) ||
            criterionList.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != criterionList.Length)
        {
            return false;
        }

        if (!TryValidateCapabilities(descriptor.VerificationCapabilities))
        {
            return false;
        }

        Dictionary<string, JsonElement> properties;
        try
        {
            using var document = JsonDocument.Parse(
                observation.Content,
                new JsonDocumentOptions { MaxDepth = 4 });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!properties.TryAdd(property.Name, property.Value.Clone()))
                {
                    return false;
                }
            }
        }
        catch (JsonException)
        {
            return false;
        }

        var criteriaById = criterionList.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var claimedCriterionIds = new HashSet<string>(StringComparer.Ordinal);
        var parsed = ImmutableArray.CreateBuilder<AcceptanceCriterionVerificationResult>();

        foreach (var capability in descriptor.VerificationCapabilities)
        {
            var hasCriterionId = properties.TryGetValue(capability.CriterionIdProperty, out var criterionValue);
            var hasOutcome = properties.TryGetValue(capability.OutcomeProperty, out var outcomeValue);

            if (!hasCriterionId && !hasOutcome)
            {
                continue;
            }

            if (!hasCriterionId ||
                !hasOutcome ||
                criterionValue.ValueKind != JsonValueKind.String ||
                outcomeValue.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            var criterionId = criterionValue.GetString();
            var outcomeText = outcomeValue.GetString();

            if (string.IsNullOrWhiteSpace(criterionId) ||
                criterionId.Length > 64 ||
                !criteriaById.TryGetValue(criterionId, out var criterion) ||
                !capability.CriterionKinds.Contains(criterion.Kind) ||
                !TryParseOutcome(outcomeText, out var outcome) ||
                !claimedCriterionIds.Add(criterionId))
            {
                return false;
            }

            var freshUntil = observedAtUtc.AddSeconds(capability.FreshnessSeconds);
            if (freshUntil <= observedAtUtc || freshUntil <= asOfUtc)
            {
                return false;
            }

            parsed.Add(new AcceptanceCriterionVerificationResult(
                criterionId,
                capability.Id,
                capability.ResultKind,
                outcome,
                descriptor.Id,
                observation.ToolCallId,
                observedAtUtc,
                freshUntil)
            {
                CriterionKind = criterion.Kind
            });
        }

        results = parsed.ToImmutable();
        return true;
    }

    public static bool TryCombine(
        ImmutableArray<AcceptanceCriterionVerificationResult> existing,
        ImmutableArray<AcceptanceCriterionVerificationResult> incoming,
        out ImmutableArray<AcceptanceCriterionVerificationResult> combined)
    {
        combined = ImmutableArray<AcceptanceCriterionVerificationResult>.Empty;

        if (existing.IsDefault ||
            incoming.IsDefault ||
            existing.Length + incoming.Length > MaximumResultsPerConversation ||
            existing.Any(item => item is null) ||
            incoming.Any(item => item is null))
        {
            return false;
        }

        var keys = new HashSet<(string CriterionId, string ToolId, string VerifierId, VerificationResultKind ResultKind)>();
        foreach (var item in existing.Concat(incoming))
        {
            var key = (item.CriterionId, item.ToolId, item.VerifierId, item.ResultKind);
            if (!keys.Add(key))
            {
                return false;
            }
        }

        combined = existing.AddRange(incoming);
        return true;
    }

    private static bool TryValidateCapabilities(ImmutableArray<VerifierCapability> capabilities)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var propertyPairs = new HashSet<string>(StringComparer.Ordinal);

        foreach (var capability in capabilities)
        {
            if (capability is null ||
                string.IsNullOrWhiteSpace(capability.Id) ||
                capability.Id.Length > 64 ||
                !Regex.IsMatch(capability.Id, "^[A-Za-z0-9][A-Za-z0-9._-]*$", RegexOptions.CultureInvariant) ||
                !ids.Add(capability.Id) ||
                !Enum.IsDefined(capability.ResultKind) ||
                capability.CriterionKinds.IsDefaultOrEmpty ||
                capability.CriterionKinds.Length > 16 ||
                capability.CriterionKinds.Any(kind =>
                    !Enum.IsDefined(kind) ||
                    !VerificationResultCompatibility.IsCompatible(capability.ResultKind, kind)) ||
                capability.CriterionKinds.Distinct().Count() != capability.CriterionKinds.Length ||
                !IsPropertyName(capability.CriterionIdProperty) ||
                !IsPropertyName(capability.OutcomeProperty) ||
                string.Equals(capability.CriterionIdProperty, capability.OutcomeProperty, StringComparison.Ordinal) ||
                capability.FreshnessSeconds is < 1 or > 604800)
            {
                return false;
            }

            var pair = capability.CriterionIdProperty + "\u001f" + capability.OutcomeProperty;
            if (!propertyPairs.Add(pair))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsPropertyName(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 128 &&
        Regex.IsMatch(value, "^[A-Za-z][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);

    private static bool TryParseOutcome(string? value, out VerificationResultOutcome outcome)
    {
        outcome = value switch
        {
            "satisfied" => VerificationResultOutcome.Satisfied,
            "failed" => VerificationResultOutcome.Failed,
            "partial" => VerificationResultOutcome.Partial,
            "inconclusive" => VerificationResultOutcome.Inconclusive,
            _ => (VerificationResultOutcome)(-1)
        };

        return Enum.IsDefined(outcome);
    }
}
