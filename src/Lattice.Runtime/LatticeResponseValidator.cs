using System.Collections.Immutable;
using Lattice.Client;

namespace Lattice.Runtime;

internal static class LatticeResponseValidator
{
    internal static bool TryValidateQuestionAnswer(
        string expectedMeaning,
        LatticeUtteranceResult? response,
        out string? error)
    {
        error = null;

        if (string.IsNullOrWhiteSpace(expectedMeaning))
        {
            error = "The expected question meaning is required.";
            return false;
        }

        if (response is null ||
            response.Kind != LatticeUtteranceResultKind.QuestionAnswered ||
            !string.Equals(response.Meaning, expectedMeaning, StringComparison.Ordinal) ||
            response.GeneratedArtifact is not null)
        {
            error = "The response is incompatible with the expected question.";
            return false;
        }

        if (response.TruthValue is { } truthValue)
        {
            if (truthValue is not (
                    LatticeTruthValue.True or
                    LatticeTruthValue.False or
                    LatticeTruthValue.Both or
                    LatticeTruthValue.Unknown))
            {
                error = "The response contains an incompatible truth value.";
                return false;
            }

            if (truthValue == LatticeTruthValue.Unknown &&
                !string.IsNullOrWhiteSpace(response.Message))
            {
                error = "An unknown truth value cannot include a substantive answer.";
                return false;
            }

            var requiresSupport = truthValue is LatticeTruthValue.True or LatticeTruthValue.Both;
            var requiresOpposition = truthValue is LatticeTruthValue.False or LatticeTruthValue.Both;

            if (!HasValidEvidence(
                    response.SupportingEvidence,
                    LatticeEvidencePolarity.Positive,
                    requiresSupport) ||
                !HasValidEvidence(
                    response.OpposingEvidence,
                    LatticeEvidencePolarity.Negative,
                    requiresOpposition))
            {
                error = "The truth value is not supported by matching sourced evidence provenance.";
                return false;
            }

            return true;
        }

        if (string.IsNullOrWhiteSpace(response.Message))
        {
            error = "A non-truth answer must include a message.";
            return false;
        }

        var hasSupportingEvidence = !response.SupportingEvidence.IsDefaultOrEmpty;
        var hasOpposingEvidence = !response.OpposingEvidence.IsDefaultOrEmpty;

        if (!hasSupportingEvidence && !hasOpposingEvidence)
        {
            error = "A non-truth answer must include sourced evidence.";
            return false;
        }

        if (!HasValidEvidence(
                response.SupportingEvidence,
                LatticeEvidencePolarity.Positive,
                hasSupportingEvidence) ||
            !HasValidEvidence(
                response.OpposingEvidence,
                LatticeEvidencePolarity.Negative,
                hasOpposingEvidence))
        {
            error = "The answer contains evidence with invalid polarity or provenance.";
            return false;
        }

        return true;
    }

    internal static bool HasValidEvidence(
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
        if (depth > 64 ||
            !Enum.IsDefined(typeof(LatticeEvidenceKind), evidence.Kind) ||
            !Enum.IsDefined(typeof(LatticeEvidencePolarity), evidence.Polarity))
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
                Enum.IsDefined(typeof(LatticeKnowledgeSourceKind), source.Kind) &&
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
