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
            if (response?.TruthValue is null)
            {
                error = $"Responder '{candidate.ResponderId}' returned an incompatible response.";
                return false;
            }

            if (!LatticeResponseValidator.TryValidateQuestionAnswer(expectedMeaning, response, out var validationError))
            {
                error = $"Responder '{candidate.ResponderId}' failed validation: {validationError}";
                return false;
            }

            var requiresSupport = response.TruthValue is LatticeTruthValue.True or LatticeTruthValue.Both;
            var requiresOpposition = response.TruthValue is LatticeTruthValue.False or LatticeTruthValue.Both;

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
}
