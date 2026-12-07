namespace Lattice.Core.Tools;

public enum ToolObservationValueType
{
    String,
    Number,
    Boolean
}

/// <summary>Declares exact outcomes that can verify one criterion from a tool observation.</summary>
public sealed record ToolObservationAcceptance(
    string CriterionId,
    string Description,
    object SatisfiedValue,
    object FailedValue,
    object? PartialValue = null);

/// <summary>
/// Explicitly maps one result property to a semantic subject and attribute.
/// The mapping is metadata, not permission to write directly to the knowledge base.
/// </summary>
public sealed record ToolObservationBinding(
    string PropertyName,
    string Subject,
    string AttributeName,
    ToolObservationValueType ValueType,
    int FreshnessSeconds = 300,
    string? CurrencySymbol = null,
    string? Unit = null,
    bool Required = true,
    ToolObservationAcceptance? Acceptance = null);

/// <summary>
/// A tool result value interpreted only through an explicit manifest binding.
/// It remains sourced observation evidence until a separate validation step accepts it.
/// </summary>
public sealed record ToolObservationSemanticEvidence(
    string Subject,
    string AttributeName,
    object Value,
    DateTimeOffset RetrievedAt,
    DateTimeOffset FreshUntil,
    Lattice.Core.Reasoning.KnowledgeSource Source,
    string ToolId,
    string? ToolCallId,
    string? FunctionName,
    string? CurrencySymbol = null,
    string? Unit = null,
    ToolObservationAcceptance? Acceptance = null);
