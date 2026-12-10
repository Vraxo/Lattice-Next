using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>
/// Projects the session's current state into the public status payload. Projection only: it reads
/// the knowledge base, objective and acceptance state and never mutates them.
/// </summary>
internal static class LatticeSessionStatusProjector
{
    internal static LatticeSessionStatus Create(
        KnowledgeBase knowledgeBase,
        ObjectiveEvaluator objectiveEvaluator,
        ConversationContext conversationContext,
        List<KnowledgePack> loadedPacks,
        ObjectiveFormula? activeObjective,
        string? activeObjectiveSource,
        ObjectiveCondition? pendingObjectiveCondition,
        SemanticWorldModel semanticWorldModel,
        AcceptanceCriteriaWorkflow acceptanceCriteriaWorkflow,
        ToolObservationSemanticEvidenceRegistrar toolObservationEvidenceRegistrar)
    {
        var evaluation = activeObjective is null
            ? null
            : objectiveEvaluator.Evaluate(activeObjective, knowledgeBase);

        return new LatticeSessionStatus(
            knowledgeBase.Facts.Count,
            knowledgeBase.Rules.Count,
            conversationContext.KnownIndividualCount,
            loadedPacks.Count)
        {
            ActiveObjective = activeObjective?.Goal,
            ActiveObjectiveSource = activeObjectiveSource,
            PendingInformationName = pendingObjectiveCondition?.Name,
            PendingInformationPrompt = pendingObjectiveCondition?.MissingValuePrompt,
            ObjectiveEvaluation = evaluation is null ? null : LatticeRuntimeSessionObjectiveMapper.MapObjectiveEvaluation(evaluation),
            ObjectiveExplanation = evaluation is null ? null : ObjectiveEvaluationFormatter.Format(evaluation),
            SemanticConceptCount = semanticWorldModel.Concepts.Length,
            SemanticRelationCount = semanticWorldModel.Relations.Length,
            SemanticDataAssertionCount = semanticWorldModel.DataAssertions.Length,
            AcceptanceCriteriaEvaluation = acceptanceCriteriaWorkflow.Evaluate(
                toolObservationEvidenceRegistrar)
        };
    }
}
