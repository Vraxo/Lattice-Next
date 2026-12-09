using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Intelligence;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>Applies explicit objective condition updates, keeping the objective source text and the pending condition in step.</summary>
internal sealed class ObjectiveConditionUpdateProcessor
{
    private readonly KnowledgeBase knowledgeBase;
    private readonly ObjectiveEvaluator objectiveEvaluator;
    private readonly ObjectiveConversationState state;
    private readonly Func<string, ObjectiveFormula, bool, string> appendObjectiveEvaluation;

    public ObjectiveConditionUpdateProcessor(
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

    public LatticeUtteranceResult ProcessConditionUpdates(
        SemanticUtterance parsedUtterance,
        ObjectiveConditionUpdateFormula update,
        bool deferObjectiveEvaluation)
    {
        var objective = state.ActiveObjective;

        if (objective is null)
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ClarificationRequired,
                "There is no active objective to update.",
                SemanticFormatter.Format(parsedUtterance));
        }

        var conditions = objective.Conditions.ToBuilder();

        foreach (var edit in update.PreferenceEdits)
        {
            var preferenceIndex = -1;

            for (var index = 0; index < conditions.Count; index++)
            {
                if (conditions[index].Name == "preference" &&
                    conditions[index].Role == ObjectiveConditionRole.Preference &&
                    conditions[index].Value is ObjectiveTextSetValue)
                {
                    preferenceIndex = index;
                    break;
                }
            }

            if (edit.Kind == ObjectivePreferenceEditKind.Add)
            {
                if (preferenceIndex < 0)
                {
                    conditions.Add(new ObjectiveCondition(
                        "preference",
                        ObjectiveConditionRole.Preference,
                        ObjectiveConditionOperator.Desires,
                        new ObjectiveTextSetValue(edit.Values),
                        edit.SourceText)
                    {
                        TargetAttribute = "tags"
                    });
                }
                else
                {
                    var existing = conditions[preferenceIndex];
                    var values = ((ObjectiveTextSetValue)existing.Value!).Values
                        .Concat(edit.Values)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToImmutableArray();
                    conditions[preferenceIndex] = existing with
                    {
                        Value = new ObjectiveTextSetValue(values)
                    };
                }
            }
            else if (preferenceIndex >= 0)
            {
                var existing = conditions[preferenceIndex];
                var values = ((ObjectiveTextSetValue)existing.Value!).Values
                    .Where(value => !edit.Values.Contains(value, StringComparer.OrdinalIgnoreCase))
                    .ToImmutableArray();

                if (values.IsDefaultOrEmpty)
                {
                    conditions.RemoveAt(preferenceIndex);
                }
                else
                {
                    conditions[preferenceIndex] = existing with
                    {
                        Value = new ObjectiveTextSetValue(values)
                    };
                }
            }
        }

        foreach (var condition in update.Conditions)
        {
            if (condition.Name == "spending-limit" &&
                condition.Role == ObjectiveConditionRole.HardConstraint &&
                !update.IsExplicitCorrection)
            {
                var currentBudget = conditions.FirstOrDefault(existing =>
                    existing.Name == condition.Name &&
                    existing.Role == ObjectiveConditionRole.HardConstraint);

                if (currentBudget is not null &&
                    !Equals(currentBudget.Value, condition.Value))
                {
                    return new LatticeUtteranceResult(
                        LatticeUtteranceResultKind.ClarificationRequired,
                        "That conflicts with the spending limit already in this plan. Do you mean to change the budget? If so, state it as an explicit correction beginning with 'Actually,'. No objective conditions were changed.",
                        SemanticFormatter.Format(parsedUtterance));
                }
            }

            var existingIndex = -1;

            for (var index = 0; index < conditions.Count; index++)
            {
                if (conditions[index].Name == condition.Name)
                {
                    existingIndex = index;
                    break;
                }
            }

            if (existingIndex >= 0)
            {
                conditions[existingIndex] = condition;
            }
            else
            {
                conditions.Add(condition);
            }
        }

        objective = objective with
        {
            Conditions = conditions.ToImmutable()
        };
        state.ActiveObjective = objective;
        var originalSource = state.ActiveObjectiveSource ?? parsedUtterance.SourceText;
        state.ActiveObjectiveSource = $"{originalSource}{Environment.NewLine}{parsedUtterance.SourceText}";
        state.PendingCondition = ObjectiveConversationWorkflow.FindPendingCondition(objective);

        var names = string.Join(", ", update.Conditions.Select(condition => condition.Name));
        var message = $"Updated objective conditions: {names}.";
        if (!deferObjectiveEvaluation)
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
}
