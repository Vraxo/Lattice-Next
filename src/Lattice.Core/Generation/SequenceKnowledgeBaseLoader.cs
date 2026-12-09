using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Core.Knowledge;

namespace Lattice.Core.Generation;

/// <summary>Reads one sequence-knowledge document, delegating its sections to the rule and validation readers.</summary>
public static class SequenceKnowledgeBaseLoader
{
    private const int SupportedFormatVersion = 1;
    private const int MaximumJsonLength = 2_097_152;
    private const int MaximumInputRules = 4096;
    private const int MaximumValidations = 4096;

    public static bool TryLoad(
        string json,
        out SequenceKnowledgeBase? knowledge,
        out string? error)
    {
        knowledge = null;
        error = null;

        if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumJsonLength)
        {
            error = "A non-empty sequence knowledge document within the supported size limit is required.";
            return false;
        }

        try
        {
            json = KnowledgeDocumentDecoder.DecodeToJsonIfNeeded(json);
            if (json.Length > MaximumJsonLength)
            {
                error = "The decoded sequence knowledge document exceeds the supported size limit.";
                return false;
            }

            using var document = JsonDocument.Parse(
                json,
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = 32
                });

            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !SequenceKnowledgeJson.HasOnlyProperties(root, "formatVersion", "inputRules", "validations") ||
                !SequenceKnowledgeJson.TryGetInt32(root, "formatVersion", out var formatVersion) ||
                formatVersion != SupportedFormatVersion ||
                !SequenceKnowledgeJson.TryGetArray(root, "inputRules", MaximumInputRules, required: true, out var inputRuleElements) ||
                inputRuleElements.GetArrayLength() == 0 ||
                !SequenceInputRuleReader.TryReadInputRules(inputRuleElements, out var inputRules, out error) ||
                !SequenceKnowledgeJson.TryGetArray(root, "validations", MaximumValidations, required: false, out var validationElements) ||
                !SequenceInputValidationReader.TryReadInputValidations(validationElements, out var validations, out error))
            {
                error ??= "The sequence knowledge metadata or input rule collection is invalid or unsupported.";
                return false;
            }

            knowledge = new SequenceKnowledgeBase(inputRules, validations);
            return true;
        }
        catch (JsonException)
        {
            error = "The sequence knowledge document is not valid JSON.";
            return false;
        }
    }

    public static bool TryLoadEmbedded(
        out SequenceKnowledgeBase? knowledge,
        out string? error) =>
        EmbeddedSequenceKnowledgeReader.TryRead(out knowledge, out error);
}
