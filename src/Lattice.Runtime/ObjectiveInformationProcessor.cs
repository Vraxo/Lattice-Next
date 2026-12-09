using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Intelligence;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>Applies a reported value to the pending objective condition it answers, asking for clarification when the value could answer more than one condition.</summary>
internal sealed class ObjectiveInformationProcessor
{
    private readonly KnowledgeBase knowledgeBase;
    private readonly ObjectiveEvaluator objectiveEvaluator;
    private readonly ObjectiveConversationState state;
    private readonly Func<string, ObjectiveFormula, bool, string> appendObjectiveEvaluation;

    public ObjectiveInformationProcessor(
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

    public LatticeUtteranceResult ProcessInformation(
        SemanticUtterance parsedUtterance,
        ObjectiveInformationFormula information,
        bool deferObjectiveEvaluation)
    {
        var objective = state.ActiveObjective;

        if (objective is null)
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ClarificationRequired,
                "There is no outstanding objective information request to answer.",
                SemanticFormatter.Format(parsedUtterance));
        }

        var pendingConditions = objective.Conditions
            .Where(condition =>
                condition.Role == ObjectiveConditionRole.HardConstraint &&
                condition.Value is null &&
                condition.ExpectedValueKind != ObjectiveConditionValueKind.None)
            .ToImmutableArray();
        var compatibleConditions = pendingConditions
            .Where(condition => IsExpectedValue(condition.ExpectedValueKind, information.Value))
            .ToImmutableArray();

        if (compatibleConditions.Length > 1)
        {
            var alternatives = string.Join(
                "; ",
                compatibleConditions.Select(condition =>
                    $"{condition.Name}: {condition.MissingValuePrompt ?? $"provide {condition.Name}"}"));

            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ClarificationRequired,
                $"That value could answer more than one outstanding condition: {alternatives}. Please name the condition you are answering. No objective conditions were changed.",
                SemanticFormatter.Format(parsedUtterance));
        }

        var pendingCondition = compatibleConditions.Length == 1
            ? compatibleConditions[0]
            : state.PendingCondition;

        if (pendingCondition is null)
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ClarificationRequired,
                "There is no outstanding objective information request to answer.",
                SemanticFormatter.Format(parsedUtterance));
        }

        if (!IsExpectedValue(pendingCondition.ExpectedValueKind, information.Value))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ClarificationRequired,
                pendingCondition.MissingValuePrompt ??
                    $"Please provide a value for {pendingCondition.Name}.",
                SemanticFormatter.Format(parsedUtterance));
        }

        var answeredCondition = pendingCondition with
        {
            Value = information.Value,
            ValueSourceText = parsedUtterance.SourceText
        };

        objective = objective with
        {
            Conditions = objective.Conditions
                .Select(condition => ReferenceEquals(condition, pendingCondition)
                    ? answeredCondition
                    : condition)
                .ToImmutableArray()
        };
        state.ActiveObjective = objective;
        var originalSource = state.ActiveObjectiveSource ?? parsedUtterance.SourceText;
        state.ActiveObjectiveSource = $"{originalSource}{Environment.NewLine}{parsedUtterance.SourceText}";
        state.PendingCondition = ObjectiveConversationWorkflow.FindPendingCondition(objective);

        var message = $"Recorded {parsedUtterance.SourceText} for {answeredCondition.Name}.";

        if (state.PendingCondition is not null)
        {
            message = $"{message} {state.PendingCondition.MissingValuePrompt}";
        }
        else if (!deferObjectiveEvaluation)
        {
            message = appendObjectiveEvaluation(message, objective, true);
        }

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.ObjectiveInformationReceived,
            message,
            SemanticFormatter.Format(new SemanticUtterance(
                UtteranceKind.Objective,
                objective,
                state.ActiveObjectiveSource)));
    }

    private static bool IsExpectedValue(
        ObjectiveConditionValueKind expectedKind,
        ObjectiveConditionValue value) =>
        expectedKind switch
        {
            ObjectiveConditionValueKind.Money => value is ObjectiveMoneyValue,
            ObjectiveConditionValueKind.Text => value is ObjectiveTextValue,
            ObjectiveConditionValueKind.TimeWindow => value is ObjectiveTimeWindowValue,
            ObjectiveConditionValueKind.Boolean => value is ObjectiveBooleanValue,
            ObjectiveConditionValueKind.Number => value is ObjectiveNumberValue,
            _ => false
        };

}
