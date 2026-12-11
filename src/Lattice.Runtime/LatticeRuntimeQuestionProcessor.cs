using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Intelligence;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

internal sealed class LatticeRuntimeQuestionProcessor
{
    private readonly SemanticWorldModel semanticWorldModel;
    private readonly SemanticWorldModelReasoner semanticWorldModelReasoner;
    private readonly QuestionFormulaResponder answerResponder;

    public LatticeRuntimeQuestionProcessor(
        KnowledgeBase knowledgeBase,
        ReasoningEngine reasoningEngine,
        SemanticWorldModel semanticWorldModel,
        SemanticWorldModelReasoner semanticWorldModelReasoner)
    {
        this.semanticWorldModel = semanticWorldModel;
        this.semanticWorldModelReasoner = semanticWorldModelReasoner;
        answerResponder = new QuestionFormulaResponder(
            knowledgeBase,
            reasoningEngine,
            semanticWorldModel,
            semanticWorldModelReasoner);
    }

    /// <summary>
    /// Answers a flagged question when its formula is one this processor owns, so the session does not have to
    /// know every question shape. Returns null when the utterance is a question of some other form.
    /// </summary>
    public LatticeUtteranceResult? TryDispatch(SemanticUtterance utterance)
    {
        if (utterance.Kind != UtteranceKind.Question)
        {
            return null;
        }

        var expectedMeaning = SemanticFormatter.Format(utterance);
        var response = utterance.Meaning switch
        {
            EnumerationRemainderQuestionFormula enumerationRemainder =>
                EnumerationRemainderQuestionResponder.Process(
                    utterance,
                    enumerationRemainder,
                    semanticWorldModel,
                    semanticWorldModelReasoner),
            ChargedParticleAccelerationFormula chargedParticleAcceleration =>
                answerResponder.ProcessChargedParticleAccelerationQuestion(utterance, chargedParticleAcceleration),
            SemanticWorldModelQuestionFormula semanticQuestion =>
                answerResponder.ProcessSemanticWorldModelQuestion(utterance, semanticQuestion),
            SemanticRelationQueryFormula relationQuery =>
                answerResponder.ProcessRelationQueryQuestion(utterance, relationQuery),
            SemanticRelationSourceQueryFormula relationSourceQuery =>
                answerResponder.ProcessRelationSourceQueryQuestion(utterance, relationSourceQuery),
            MultiItemClassificationFormula classification =>
                answerResponder.ProcessClassificationQuestion(utterance, classification),
            ChoiceQuestionFormula choiceQuestion =>
                answerResponder.ProcessChoiceQuestion(utterance, choiceQuestion),
            DefinitionQuestionFormula definition =>
                answerResponder.ProcessDefinitionQuestion(utterance, definition),
            _ => null
        };

        if (response?.Kind != LatticeUtteranceResultKind.QuestionAnswered)
        {
            return response;
        }

        if (LatticeResponseValidator.TryValidateQuestionAnswer(expectedMeaning, response, out _))
        {
            return response;
        }

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.InformationUnavailable,
            "I couldn't validate enough sourced evidence to answer that question.",
            expectedMeaning);
    }
}
