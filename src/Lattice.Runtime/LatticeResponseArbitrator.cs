using System.Collections.Immutable;
using Lattice.Client;

namespace Lattice.Runtime;

internal static class LatticeResponseArbitrator
{
    internal static bool TryArbitrateTruthQuestion(
        string expectedMeaning,
        IReadOnlyList<(string ResponderId, LatticeUtteranceResult Response)> candidates,
        out LatticeUtteranceResult? result,
        out string? error)
    {
        result = null;
        error = null;

        if (string.IsNullOrWhiteSpace(expectedMeaning))
        {
            error = "The expected question meaning is required.";
            return false;
        }

        if (candidates is null || candidates.Count == 0)
        {
            error = "At least one response candidate is required.";
            return false;
        }

        var responderIds = new HashSet<string>(StringComparer.Ordinal);
        var supportingEvidence = ImmutableArray.CreateBuilder<LatticeEvidence>();
        var opposingEvidence = ImmutableArray.CreateBuilder<LatticeEvidence>();
        var hasSupport = false;
        var hasOpposition = false;

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate.ResponderId) ||
                !responderIds.Add(candidate.ResponderId))
            {
                error = "Response candidate identities must be non-empty and unique.";
                return false;
            }

            var response = candidate.Response;
            if (response is null ||
                response.Kind != LatticeUtteranceResultKind.QuestionAnswered ||
                response.TruthValue is null ||
                response.TruthValue is not (
                    LatticeTruthValue.True or
                    LatticeTruthValue.False or
                    LatticeTruthValue.Both or
                    LatticeTruthValue.Unknown) ||
                !string.Equals(response.Meaning, expectedMeaning, StringComparison.Ordinal))
            {
                error = $"Responder '{candidate.ResponderId}' returned an incompatible response.";
                return false;
            }

            var requiresSupport = response.TruthValue is LatticeTruthValue.True or LatticeTruthValue.Both;
            var requiresOpposition = response.TruthValue is LatticeTruthValue.False or LatticeTruthValue.Both;

            if (!HasValidEvidence(response.SupportingEvidence, LatticeEvidencePolarity.Positive, requiresSupport) ||
                !HasValidEvidence(response.OpposingEvidence, LatticeEvidencePolarity.Negative, requiresOpposition))
            {
                error = $"Responder '{candidate.ResponderId}' returned a truth value without matching provenance.";
                return false;
            }

            if (requiresSupport)
            {
                hasSupport = true;
                supportingEvidence.AddRange(response.SupportingEvidence);
            }

            if (requiresOpposition)
            {
                hasOpposition = true;
                opposingEvidence.AddRange(response.OpposingEvidence);
            }
        }

        var truthValue = (hasSupport, hasOpposition) switch
        {
            (true, false) => LatticeTruthValue.True,
            (false, true) => LatticeTruthValue.False,
            (true, true) => LatticeTruthValue.Both,
            _ => LatticeTruthValue.Unknown
        };

        result = new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            Meaning: expectedMeaning,
            TruthValue: truthValue,
            SupportingEvidence: supportingEvidence.ToImmutable(),
            OpposingEvidence: opposingEvidence.ToImmutable());
        return true;
    }

    private static bool HasValidEvidence(
        ImmutableArray<LatticeEvidence> evidence,
        LatticeEvidencePolarity expectedPolarity,
        bool required)
    {
        if (required != !evidence.IsDefaultOrEmpty)
        {
            return false;
        }

        if (!required)
        {
            return true;
        }

        return evidence.All(item =>
            item is not null &&
            item.Polarity == expectedPolarity &&
            HasProvenance(item, 0));
    }

    private static bool HasProvenance(LatticeEvidence evidence, int depth)
    {
        if (depth > 64)
        {
            return false;
        }

        var hasSources = !evidence.Sources.IsDefaultOrEmpty;
        var hasPremises = !evidence.Premises.IsDefaultOrEmpty;

        if (!hasSources && !hasPremises)
        {
            return false;
        }

        if (hasSources && !evidence.Sources.All(source =>
                source is not null &&
                (!string.IsNullOrWhiteSpace(source.SourceText) ||
                 !string.IsNullOrWhiteSpace(source.SourceId))))
        {
            return false;
        }

        return !hasPremises || evidence.Premises.All(premise =>
            premise is not null &&
            HasProvenance(premise, depth + 1));
    }
}
