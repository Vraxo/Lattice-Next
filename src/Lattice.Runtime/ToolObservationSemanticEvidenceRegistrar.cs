using System.Collections.Immutable;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;
using Lattice.Core.Tools;

namespace Lattice.Runtime;

/// <summary>
/// Admits explicitly mapped, fresh observations whose typed values match the active objective.
/// </summary>
internal sealed class ToolObservationSemanticEvidenceRegistrar
{
    private readonly KnowledgeBase knowledgeBase;
    private readonly ObjectiveEvaluator objectiveEvaluator;
    private readonly Func<ObjectiveFormula?> getActiveObjective;

    public ToolObservationSemanticEvidenceRegistrar(
        KnowledgeBase knowledgeBase,
        ObjectiveEvaluator objectiveEvaluator,
        Func<ObjectiveFormula?> getActiveObjective)
    {
        this.knowledgeBase = knowledgeBase;
        this.objectiveEvaluator = objectiveEvaluator;
        this.getActiveObjective = getActiveObjective;
    }

    public void Add(ImmutableArray<ToolObservationSemanticEvidence> evidence)
    {
        var objective = getActiveObjective();

        if (objective is null)
        {
            return;
        }

        foreach (var item in evidence)
        {
            if (item is null)
            {
                continue;
            }

            Add(item, objective);
        }
    }

    private static bool TryCreateObjectiveValue(
        ToolObservationSemanticEvidence evidence,
        out ObjectiveConditionValue? value)
    {
        value = null;

        if (evidence.Value is string text &&
            !string.IsNullOrWhiteSpace(text) &&
            text.Length <= 2048)
        {
            value = new ObjectiveTextValue(text);
            return true;
        }

        if (evidence.Value is bool boolean)
        {
            value = new ObjectiveBooleanValue(boolean);
            return true;
        }

        if (evidence.Value is decimal numericAmount &&
            numericAmount >= 0m &&
            !string.IsNullOrWhiteSpace(evidence.Unit) &&
            evidence.Unit.Length <= 32 &&
            evidence.CurrencySymbol is null)
        {
            value = new ObjectiveNumberValue(numericAmount, evidence.Unit);
            return true;
        }

        if (evidence.Value is decimal amount &&
            amount >= 0m &&
            !string.IsNullOrWhiteSpace(evidence.CurrencySymbol) &&
            evidence.CurrencySymbol.Length <= 8)
        {
            value = new ObjectiveMoneyValue(amount, evidence.CurrencySymbol);
            return true;
        }

        return false;
    }

    private void Add(ToolObservationSemanticEvidence evidence, ObjectiveFormula objective)
    {
        var now = DateTimeOffset.UtcNow;

        if (evidence.Source is null ||
            !TryCreateObjectiveValue(evidence, out var objectiveValue) ||
            string.IsNullOrWhiteSpace(evidence.Subject) ||
            evidence.Subject.Length > 256 ||
            string.IsNullOrWhiteSpace(evidence.AttributeName) ||
            evidence.AttributeName.Length > 64 ||
            evidence.RetrievedAt == default ||
            evidence.RetrievedAt > now.AddMinutes(5) ||
            evidence.FreshUntil <= now ||
            evidence.FreshUntil <= evidence.RetrievedAt ||
            string.IsNullOrWhiteSpace(evidence.ToolId) ||
            evidence.ToolId.Length > 128 ||
            (evidence.ToolCallId?.Length > 256) ||
            (evidence.FunctionName?.Length > 128) ||
            evidence.Source.Kind != KnowledgeSourceKind.ExternalObservation ||
            string.IsNullOrWhiteSpace(evidence.Source.SourceText) ||
            evidence.Source.SourceText.Length > 4000 ||
            string.IsNullOrWhiteSpace(evidence.Source.SourceId))
        {
            return;
        }

        var candidate = new SemanticIdentifier(evidence.Subject);
        var knownCandidate = knowledgeBase.Attributes.Any(attribute =>
            attribute.Subject == candidate);

        if (!knownCandidate)
        {
            return;
        }

        var matchingConditions = objective.Conditions
            .Where(condition =>
                string.Equals(
                    condition.TargetAttribute,
                    evidence.AttributeName,
                    StringComparison.OrdinalIgnoreCase) &&
                condition.Value is not null)
            .ToArray();

        if (matchingConditions.Length == 0 ||
            matchingConditions.Any(condition => condition.Value?.GetType() != objectiveValue!.GetType()))
        {
            return;
        }

        if (objectiveValue is ObjectiveMoneyValue money &&
            matchingConditions
                .Select(condition => condition.Value)
                .OfType<ObjectiveMoneyValue>()
                .Any(expected => !string.Equals(
                    expected.CurrencySymbol,
                    money.CurrencySymbol,
                    StringComparison.Ordinal)))
        {
            return;
        }

        if (objectiveValue is ObjectiveNumberValue number &&
            matchingConditions
                .Select(condition => condition.Value)
                .OfType<ObjectiveNumberValue>()
                .Any(expected => !string.Equals(
                    expected.Unit,
                    number.Unit,
                    StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var hasExistingAttribute = knowledgeBase.Attributes.Any(attribute =>
            attribute.Subject == candidate &&
            string.Equals(
                attribute.Name.Value,
                evidence.AttributeName,
                StringComparison.OrdinalIgnoreCase));
        var hasOutstandingRequest = objectiveEvaluator
            .Evaluate(objective, knowledgeBase)
            .EvidenceRequests
            .Any(request =>
                string.Equals(request.Candidate.Value, candidate.Value, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(request.AttributeName, evidence.AttributeName, StringComparison.OrdinalIgnoreCase));
        var hasPreferenceTarget = matchingConditions.Any(condition =>
            condition.Role == ObjectiveConditionRole.Preference);

        if (!hasExistingAttribute && !hasOutstandingRequest && !hasPreferenceTarget)
        {
            return;
        }

        var sourceText =
            $"{evidence.Source.SourceText} Tool: {evidence.ToolId}; function: {evidence.FunctionName ?? "unknown"}; call: {evidence.ToolCallId ?? "unknown"}.";

        var attribute = new KnowledgeAttribute(
            candidate,
            new SemanticIdentifier(evidence.AttributeName),
            objectiveValue!,
            sourceText,
            KnowledgeSourceKind.ExternalObservation,
            SourceId: evidence.Source.SourceId)
        {
            RetrievedAt = evidence.RetrievedAt,
            FreshUntil = evidence.FreshUntil,
            RequiresFreshness = true
        };

        knowledgeBase.TryAddAttribute(attribute, out _);
    }
}
