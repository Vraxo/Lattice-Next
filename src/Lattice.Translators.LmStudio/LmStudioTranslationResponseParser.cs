using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Core.Intelligence;
using Lattice.Core.Language;
using Lattice.Core.Semantics;

namespace Lattice.Translators.LmStudio;

/// <summary>Validates the model's translation JSON and turns each candidate into a parsed LCE utterance.</summary>
internal static class LmStudioTranslationResponseParser
{
    private const int MaximumCandidates = 4;

    internal static SemanticTranslationResponse Parse(string content, LceParser parser)
    {
        using var document = JsonDocument.Parse(content);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("status", out var statusElement) ||
            statusElement.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("candidates", out var candidatesElement) ||
            candidatesElement.ValueKind != JsonValueKind.Array ||
            candidatesElement.GetArrayLength() > MaximumCandidates)
        {
            throw new JsonException(
                "The translator response must contain a candidates array with no more than four entries.");
        }

        var outcome = statusElement.GetString() switch
        {
            "translated" => SemanticTranslationOutcome.Translated,
            "ambiguous" => SemanticTranslationOutcome.Ambiguous,
            "unsupported" => SemanticTranslationOutcome.Unsupported,
            _ => throw new JsonException("The translator status must be translated, ambiguous, or unsupported.")
        };
        var message = root.TryGetProperty("message", out var messageElement)
            ? messageElement.ValueKind switch
            {
                JsonValueKind.String => messageElement.GetString(),
                JsonValueKind.Null => null,
                _ => throw new JsonException("The translator message must be a string or null.")
            }
            : throw new JsonException("The translator response is missing its message property.");
        var candidates = ImmutableArray.CreateBuilder<SemanticTranslationCandidate>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var candidateElement in candidatesElement.EnumerateArray())
        {
            if (candidateElement.ValueKind != JsonValueKind.String)
            {
                throw new JsonException("Every translation candidate must be an LCE string.");
            }

            var lce = candidateElement.GetString();

            if (string.IsNullOrWhiteSpace(lce))
            {
                throw new JsonException("Translation candidates cannot be empty.");
            }

            var parsed = parser.Parse(lce);

            if (!parsed.IsSuccess || parsed.Utterance is null)
            {
                return new SemanticTranslationResponse(
                    ImmutableArray<SemanticTranslationCandidate>.Empty,
                    $"The model returned a candidate that is not valid LCE 0.9 ({JsonSerializer.Serialize(lce)}): {parsed.Error}")
                {
                    Outcome = SemanticTranslationOutcome.Invalid
                };
            }

            var key = SemanticFormatter.Format(parsed.Utterance);

            if (seen.Add(key))
            {
                candidates.Add(new SemanticTranslationCandidate(
                    parsed.Utterance.Kind,
                    parsed.Utterance.Meaning,
                    lce));
            }
        }

        var result = candidates.ToImmutable();
        var countMatches = outcome switch
        {
            SemanticTranslationOutcome.Translated => result.Length == 1,
            SemanticTranslationOutcome.Ambiguous => result.Length >= 2,
            SemanticTranslationOutcome.Unsupported => result.IsEmpty,
            _ => false
        };

        if (!countMatches)
        {
            return new SemanticTranslationResponse(ImmutableArray<SemanticTranslationCandidate>.Empty, "The translator status does not match the number of distinct candidates.")
            {
                Outcome = SemanticTranslationOutcome.Invalid
            };
        }

        return new SemanticTranslationResponse(result, message) { Outcome = outcome };
    }
}
