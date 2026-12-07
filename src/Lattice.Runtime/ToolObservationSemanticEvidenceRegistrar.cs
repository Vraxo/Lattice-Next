using System.Collections.Immutable;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;
using Lattice.Core.Tools;

namespace Lattice.Runtime;

/// <summary>
/// Retains bounded, fresh, explicitly mapped observations separately from trusted knowledge.
/// Matching observations may also be admitted as evidence for the active objective.
/// </summary>
internal sealed class ToolObservationSemanticEvidenceRegistrar
{
    private const int MaximumRetainedObservations = 256;
    private readonly List<ToolObservationSemanticEvidence> observations = [];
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
        var now = DateTimeOffset.UtcNow;

        foreach (var item in evidence)
        {
            if (item is null || !IsValid(item, now))
            {
                continue;
            }

            observations.RemoveAll(existing =>
                string.Equals(existing.Subject, item.Subject, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(existing.AttributeName, item.AttributeName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(existing.Source.SourceId, item.Source.SourceId, StringComparison.Ordinal));

            observations.Add(item);

            if (observations.Count > MaximumRetainedObservations)
            {
                observations.RemoveAt(0);
            }

            if (objective is not null)
            {
                AddToObjective(item, objective);
            }
        }

        observations.RemoveAll(item => item.FreshUntil <= now);
    }

    public ImmutableArray<ToolObservationSemanticEvidence> GetCurrent(
        string subject,
        string attributeName)
    {
        var now = DateTimeOffset.UtcNow;
        observations.RemoveAll(item => item.FreshUntil <= now);

        return observations
            .Where(item =>
                string.Equals(item.Subject, subject, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.AttributeName, attributeName, StringComparison.OrdinalIgnoreCase) &&
                item.FreshUntil > now)
            .OrderByDescending(item => item.RetrievedAt)
            .ToImmutableArray();
    }

    public ImmutableArray<ToolObservationSemanticEvidence> GetCurrentAll()
    {
        var now = DateTimeOffset.UtcNow;
        observations.RemoveAll(item => item.FreshUntil <= now);

        return observations
            .Where(item => item.RetrievedAt <= now && item.FreshUntil > now)
            .ToImmutableArray();
    }

    private static bool IsValid(ToolObservationSemanticEvidence evidence, DateTimeOffset now) =>
        evidence.Source is not null &&
        TryCreateObjectiveValue(evidence, out _) &&
        !string.IsNullOrWhiteSpace(evidence.Subject) &&
        evidence.Subject.Length <= 256 &&
        !string.IsNullOrWhiteSpace(evidence.AttributeName) &&
        evidence.AttributeName.Length <= 64 &&
        evidence.RetrievedAt != default &&
        evidence.RetrievedAt <= now.AddMinutes(5) &&
        evidence.FreshUntil > now &&
        evidence.FreshUntil > evidence.RetrievedAt &&
        !string.IsNullOrWhiteSpace(evidence.ToolId) &&
        evidence.ToolId.Length <= 128 &&
        (evidence.ToolCallId is null || evidence.ToolCallId.Length <= 256) &&
        (evidence.FunctionName is null || evidence.FunctionName.Length <= 128) &&
        evidence.Source.Kind == KnowledgeSourceKind.ExternalObservation &&
        !string.IsNullOrWhiteSpace(evidence.Source.SourceText) &&
        evidence.Source.SourceText.Length <= 4000 &&
        !string.IsNullOrWhiteSpace(evidence.Source.SourceId);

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
            evidence.CurrencySymbol.Length <= 8 &&
            evidence.Unit is null)
        {
            value = new ObjectiveMoneyValue(amount, evidence.CurrencySymbol);
            return true;
        }

        return false;
    }

    private void AddToObjective(ToolObservationSemanticEvidence evidence, ObjectiveFormula objective)
    {
        if (!TryCreateObjectiveValue(evidence, out var objectiveValue))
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
