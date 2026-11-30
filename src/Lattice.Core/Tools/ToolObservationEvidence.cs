using System.Globalization;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Tools;

/// <summary>
/// A narrowly parsed value from an external tool result, retaining its source.
/// </summary>
public sealed record ToolObservationEvidence(
    decimal NumericValue,
    KnowledgeSource Source,
    string ToolId,
    string? ToolCallId,
    string? FunctionName);

public static class ToolObservationEvidenceParser
{
    private const int MaximumNumericContentLength = 128;

    public static bool TryCreateNumeric(
        ToolObservation? observation,
        out ToolObservationEvidence evidence)
    {
        evidence = null!;

        if (observation is null ||
            string.IsNullOrWhiteSpace(observation.ToolId) ||
            observation.Content.Length > MaximumNumericContentLength ||
            !decimal.TryParse(
                observation.Content,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var value))
        {
            return false;
        }

        var sourceText = $"Tool '{observation.FunctionName ?? observation.ToolId}' returned '{observation.Content}'.";
        var source = new KnowledgeSource(
            KnowledgeSourceKind.ExternalObservation,
            sourceText,
            SourceId: observation.ToolCallId ?? observation.ToolId);

        evidence = new ToolObservationEvidence(
            value,
            source,
            observation.ToolId,
            observation.ToolCallId,
            observation.FunctionName);
        return true;
    }
}
