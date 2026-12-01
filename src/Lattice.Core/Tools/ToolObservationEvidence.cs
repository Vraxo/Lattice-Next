using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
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

/// <summary>
/// One primitive property projected from a structured external tool result.
/// The JSON kind determines which value member is populated.
/// </summary>
public sealed record ToolObservationProperty(
    string Name,
    JsonValueKind Kind,
    string? TextValue = null,
    decimal? NumericValue = null,
    bool? BooleanValue = null);

/// <summary>
/// A bounded flat JSON object projected into typed properties without accepting it as knowledge.
/// </summary>
public sealed record ToolObservationStructuredEvidence(
    ImmutableArray<ToolObservationProperty> Properties,
    KnowledgeSource Source,
    string ToolId,
    string? ToolCallId,
    string? FunctionName);

public static class ToolObservationEvidenceParser
{
    private const int MaximumNumericContentLength = 128;
    private const int MaximumStructuredContentLength = 16_384;
    private const int MaximumStructuredProperties = 32;
    private const int MaximumPropertyNameLength = 128;
    private const int MaximumTextValueLength = 2_048;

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
        var source = CreateSource(observation, sourceText);

        evidence = new ToolObservationEvidence(
            value,
            source,
            observation.ToolId,
            observation.ToolCallId,
            observation.FunctionName);
        return true;
    }

    public static bool TryCreateStructured(
        ToolObservation? observation,
        out ToolObservationStructuredEvidence evidence)
    {
        evidence = null!;

        if (observation is null ||
            string.IsNullOrWhiteSpace(observation.ToolId) ||
            string.IsNullOrWhiteSpace(observation.Content) ||
            observation.Content.Length > MaximumStructuredContentLength)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(
                observation.Content,
                new JsonDocumentOptions { MaxDepth = 4 });

            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            var properties = ImmutableArray.CreateBuilder<ToolObservationProperty>();
            var names = new HashSet<string>(StringComparer.Ordinal);

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (properties.Count >= MaximumStructuredProperties ||
                    string.IsNullOrWhiteSpace(property.Name) ||
                    property.Name.Length > MaximumPropertyNameLength ||
                    !names.Add(property.Name) ||
                    !TryCreateProperty(property, out var projected))
                {
                    return false;
                }

                properties.Add(projected);
            }

            if (properties.Count == 0)
            {
                return false;
            }

            var sourceText =
                $"Tool '{observation.FunctionName ?? observation.ToolId}' returned a structured JSON observation.";
            evidence = new ToolObservationStructuredEvidence(
                properties.ToImmutable(),
                CreateSource(observation, sourceText),
                observation.ToolId,
                observation.ToolCallId,
                observation.FunctionName);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryCreateProperty(
        JsonProperty property,
        out ToolObservationProperty projected)
    {
        projected = null!;

        switch (property.Value.ValueKind)
        {
            case JsonValueKind.String:
                var text = property.Value.GetString();
                if (text is null || text.Length > MaximumTextValueLength)
                {
                    return false;
                }

                projected = new ToolObservationProperty(
                    property.Name,
                    JsonValueKind.String,
                    TextValue: text);
                return true;

            case JsonValueKind.Number:
                if (!property.Value.TryGetDecimal(out var number))
                {
                    return false;
                }

                projected = new ToolObservationProperty(
                    property.Name,
                    JsonValueKind.Number,
                    NumericValue: number);
                return true;

            case JsonValueKind.True:
            case JsonValueKind.False:
                projected = new ToolObservationProperty(
                    property.Name,
                    property.Value.ValueKind,
                    BooleanValue: property.Value.GetBoolean());
                return true;

            case JsonValueKind.Null:
                projected = new ToolObservationProperty(
                    property.Name,
                    JsonValueKind.Null);
                return true;

            default:
                return false;
        }
    }

    private static KnowledgeSource CreateSource(
        ToolObservation observation,
        string sourceText) =>
        new(
            KnowledgeSourceKind.ExternalObservation,
            sourceText,
            SourceId: observation.ToolCallId ?? observation.ToolId);
}
