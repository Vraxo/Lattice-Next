using System.Collections.Immutable;
using System.Globalization;
using Lattice.Client;
using Lattice.Core.Intelligence;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>Applies candidate attribute evidence to the active objective, asking for clarification when a candidate or an outstanding request is ambiguous.</summary>
internal sealed class ObjectiveCandidateInformationProcessor
{
    private readonly KnowledgeBase knowledgeBase;
    private readonly ObjectiveEvaluator objectiveEvaluator;
    private readonly ObjectiveConversationState state;
    private readonly Func<string, ObjectiveFormula, bool, string> appendObjectiveEvaluation;

    public ObjectiveCandidateInformationProcessor(
        KnowledgeBase knowledgeBase,
        ObjectiveEvaluator objectiveEvaluator,
        ObjectiveConversationState state,
        Func<string, ObjectiveFormula, bool, string> appendObjectiveEvaluation)
    {
        this.knowledgeBase = knowledgeBase;
        this.objectiveEvaluator = objectiveEvaluator;
        this.state = state;
        this.appendObjectiveEvaluation = appendObjectiveEvaluation;
    }

    public LatticeUtteranceResult ProcessCandidateInformation(
        SemanticUtterance parsedUtterance,
        ObjectiveCandidateInformationFormula information,
        bool deferObjectiveEvaluation)
    {
        var objective = state.ActiveObjective;

        if (objective is null)
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ClarificationRequired,
                "There is no active objective requesting candidate information.",
                SemanticFormatter.Format(parsedUtterance));
        }

        var candidate = new SemanticIdentifier(information.Candidate.Value);
        var attribute = new SemanticIdentifier(information.Attribute.Value);
        var candidateEvidenceRequests = objectiveEvaluator
            .Evaluate(objective, knowledgeBase)
            .EvidenceRequests
            .Where(request =>
                string.Equals(request.AttributeName, attribute.Value, StringComparison.OrdinalIgnoreCase))
            .ToImmutableArray();

        if (candidate.Value.Equals("it", StringComparison.OrdinalIgnoreCase) ||
            candidate.Value.Equals("that one", StringComparison.OrdinalIgnoreCase) ||
            candidate.Value.Equals("this one", StringComparison.OrdinalIgnoreCase))
        {
            var possibleCandidates = candidateEvidenceRequests
                .Select(request => request.Candidate)
                .Distinct()
                .ToImmutableArray();

            if (possibleCandidates.Length > 1)
            {
                var candidateNames = string.Join(
                    ", ",
                    possibleCandidates.Select(possibleCandidate => possibleCandidate.Value));

                return new LatticeUtteranceResult(
                    LatticeUtteranceResultKind.ClarificationRequired,
                    $"Which candidate do you mean? I still need the {attribute.Value} for {candidateNames}. No candidate information was changed.",
                    SemanticFormatter.Format(parsedUtterance));
            }

            if (possibleCandidates.Length == 1)
            {
                candidate = possibleCandidates[0];
            }
        }

        var matchingRequests = candidateEvidenceRequests
            .Where(request =>
                string.Equals(request.Candidate.Value, candidate.Value, StringComparison.OrdinalIgnoreCase))
            .ToImmutableArray();
        var existingAttribute = knowledgeBase.Attributes.FirstOrDefault(existing =>
            string.Equals(existing.Subject.Value, candidate.Value, StringComparison.OrdinalIgnoreCase) &&
            existing.Name == attribute);

        if (matchingRequests.Length > 1)
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ClarificationRequired,
                "I have more than one outstanding request for that candidate attribute. Please clarify which value you mean. No candidate information was changed.",
                SemanticFormatter.Format(parsedUtterance));
        }

        if (matchingRequests.IsDefaultOrEmpty && existingAttribute is null)
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ClarificationRequired,
                $"I don't currently have an outstanding request for the {attribute.Value} of {candidate.Value}. No candidate information was changed.",
                SemanticFormatter.Format(parsedUtterance));
        }

        var storedCandidate = matchingRequests.IsDefaultOrEmpty
            ? existingAttribute!.Subject
            : matchingRequests[0].Candidate;
        var requestedConditionName = matchingRequests.IsDefaultOrEmpty
            ? null
            : matchingRequests[0].ConditionName;
        var condition = objective.Conditions.FirstOrDefault(candidateCondition =>
            candidateCondition.Role == ObjectiveConditionRole.HardConstraint &&
            candidateCondition.TargetAttribute == attribute.Value &&
            (requestedConditionName is null || candidateCondition.Name == requestedConditionName));

        var hasCompatibleValue = condition is not null &&
            (condition.Operator switch
            {
                ObjectiveConditionOperator.AtMost =>
                    (condition.Value is ObjectiveMoneyValue && information.Value is ObjectiveMoneyValue) ||
                    (condition.Value is ObjectiveNumberValue && information.Value is ObjectiveNumberValue),
                ObjectiveConditionOperator.Excludes =>
                    condition.Value is ObjectiveTextValue && information.Value is ObjectiveTextValue,
                ObjectiveConditionOperator.Equals =>
                    condition.Value?.GetType() == information.Value.GetType(),
                _ => false
            });

        if (!hasCompatibleValue)
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ClarificationRequired,
                $"The supplied value type does not match the requested attribute for {candidate.Value}. No candidate information was changed.",
                SemanticFormatter.Format(parsedUtterance));
        }

        if (!knowledgeBase.TryAddAttribute(
            new KnowledgeAttribute(
                storedCandidate,
                attribute,
                information.Value,
                parsedUtterance.SourceText,
                KnowledgeSourceKind.UserAssertion),
            out var error))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.StatementRejected,
                error ?? "The candidate information could not be stored.",
                SemanticFormatter.Format(parsedUtterance));
        }

        var originalSource = state.ActiveObjectiveSource ?? objective.Goal;
        state.ActiveObjectiveSource = $"{originalSource}{Environment.NewLine}{parsedUtterance.SourceText}";

        var message = information.Value switch
        {
            ObjectiveMoneyValue money =>
                $"Recorded {storedCandidate.Value}'s total cost as {money.CurrencySymbol}{money.Amount.ToString(CultureInfo.InvariantCulture)}.",
            ObjectiveTextValue text =>
                $"Recorded {storedCandidate.Value}'s {attribute.Value} as {text.Value}.",
            _ => $"Recorded candidate evidence for {storedCandidate.Value}."
        };
        if (!deferObjectiveEvaluation)
        {
            message = appendObjectiveEvaluation(message, objective, includeMessage: true);
        }

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.ObjectiveInformationReceived,
            message,
            SemanticFormatter.Format(parsedUtterance));
    }
}
