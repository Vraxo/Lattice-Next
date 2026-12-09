using Lattice.Client;
using Lattice.Core.Intelligence;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

internal sealed class ObjectiveConversationWorkflow
{
    private readonly KnowledgeBase knowledgeBase;
    private readonly ObjectiveEvaluator objectiveEvaluator;
    private readonly ObjectiveConversationState state;
    private readonly ObjectiveCandidateInformationProcessor candidateInformationProcessor;
    private readonly ObjectiveConditionUpdateProcessor conditionUpdateProcessor;
    private readonly ObjectiveInformationProcessor informationProcessor;

    public ObjectiveConversationWorkflow(
        KnowledgeBase knowledgeBase,
        ObjectiveEvaluator objectiveEvaluator,
        Func<ObjectiveFormula?> getActiveObjective,
        Action<ObjectiveFormula?> setActiveObjective,
        Func<string?> getActiveObjectiveSource,
        Action<string?> setActiveObjectiveSource,
        Func<ObjectiveCondition?> getPendingCondition,
        Action<ObjectiveCondition?> setPendingCondition)
    {
        this.knowledgeBase = knowledgeBase;
        this.objectiveEvaluator = objectiveEvaluator;
        state = new ObjectiveConversationState(
            getActiveObjective,
            setActiveObjective,
            getActiveObjectiveSource,
            setActiveObjectiveSource,
            getPendingCondition,
            setPendingCondition);
        Func<string, ObjectiveFormula, bool, string> appendObjectiveEvaluation =
            (message, objective, includeMessage) => AppendObjectiveEvaluation(message, objective, includeMessage);
        candidateInformationProcessor = new ObjectiveCandidateInformationProcessor(
            knowledgeBase,
            objectiveEvaluator,
            state,
            appendObjectiveEvaluation);
        conditionUpdateProcessor = new ObjectiveConditionUpdateProcessor(
            knowledgeBase,
            objectiveEvaluator,
            state,
            appendObjectiveEvaluation);
        informationProcessor = new ObjectiveInformationProcessor(
            knowledgeBase,
            objectiveEvaluator,
            state,
            appendObjectiveEvaluation);
    }

    /// <summary>
    /// Handles the utterance kinds that carry objective information, so the session only forwards them.
    /// Returns null when the utterance is not one of them.
    /// </summary>
    public LatticeUtteranceResult? TryProcess(
        SemanticUtterance parsedUtterance,
        bool deferObjectiveEvaluation) =>
        parsedUtterance.Kind switch
        {
            UtteranceKind.ObjectiveCandidateInformation
                when parsedUtterance.Meaning is ObjectiveCandidateInformationFormula candidateInformation =>
                candidateInformationProcessor.ProcessCandidateInformation(parsedUtterance, candidateInformation, deferObjectiveEvaluation),
            UtteranceKind.ObjectiveInformation
                when parsedUtterance.Meaning is ObjectiveInformationFormula information =>
                informationProcessor.ProcessInformation(parsedUtterance, information, deferObjectiveEvaluation),
            UtteranceKind.ObjectiveConditionUpdate
                when parsedUtterance.Meaning is ObjectiveConditionUpdateFormula conditionUpdate =>
                conditionUpdateProcessor.ProcessConditionUpdates(parsedUtterance, conditionUpdate, deferObjectiveEvaluation),
            UtteranceKind.Objective
                when parsedUtterance.Meaning is ObjectiveFormula objective =>
                ProcessObjective(parsedUtterance, objective),
            _ => null
        };

    /// <summary>
    /// Retains a newly stated objective, asks for the first missing condition, or reports the objective back with
    /// its evaluation. The session forwards the utterance here because this workflow owns the objective state.
    /// </summary>
    public LatticeUtteranceResult ProcessObjective(
        SemanticUtterance parsedUtterance,
        ObjectiveFormula objective)
    {
        state.ActiveObjective = objective;
        state.ActiveObjectiveSource = parsedUtterance.SourceText;
        state.PendingCondition = FindPendingCondition(objective);

        if (state.PendingCondition is { } pendingObjectiveCondition)
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ClarificationRequired,
                pendingObjectiveCondition.MissingValuePrompt ??
                    $"What value should I use for {pendingObjectiveCondition.Name}?",
                SemanticFormatter.Format(parsedUtterance));
        }

        var message = AppendObjectiveEvaluation(
            $"I've retained this objective: {objective.Goal}.",
            objective,
            includeMessage: false);

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.ObjectiveReceived,
            message,
            SemanticFormatter.Format(parsedUtterance));
    }

    public string AppendObjectiveEvaluation(
        string message,
        ObjectiveFormula objective,
        bool includeMessage = true)
    {
        var response = ObjectiveResponseFormatter.Format(
            objectiveEvaluator.Evaluate(objective, knowledgeBase));

        if (string.IsNullOrWhiteSpace(response))
        {
            return message;
        }

        return string.IsNullOrWhiteSpace(message) || !includeMessage
            ? response
            : $"{message}{Environment.NewLine}{response}";
    }

    public static ObjectiveCondition? FindPendingCondition(ObjectiveFormula objective) =>
        objective.Conditions.FirstOrDefault(condition =>
            condition.Role == ObjectiveConditionRole.HardConstraint &&
            condition.Value is null &&
            condition.ExpectedValueKind != ObjectiveConditionValueKind.None);
}
