using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Intelligence;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

internal sealed class LatticeRuntimeQuestionProcessor
{
    private readonly KnowledgeBase knowledgeBase;
    private readonly ReasoningEngine reasoningEngine;
    private readonly SemanticWorldModel semanticWorldModel;
    private readonly SemanticWorldModelReasoner semanticWorldModelReasoner;

    public LatticeRuntimeQuestionProcessor(
        KnowledgeBase knowledgeBase,
        ReasoningEngine reasoningEngine,
        SemanticWorldModel semanticWorldModel,
        SemanticWorldModelReasoner semanticWorldModelReasoner)
    {
        this.knowledgeBase = knowledgeBase;
        this.reasoningEngine = reasoningEngine;
        this.semanticWorldModel = semanticWorldModel;
        this.semanticWorldModelReasoner = semanticWorldModelReasoner;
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

        return utterance.Meaning switch
        {
            EnumerationRemainderQuestionFormula enumerationRemainder =>
                EnumerationRemainderQuestionResponder.Process(
                    utterance,
                    enumerationRemainder,
                    semanticWorldModel,
                    semanticWorldModelReasoner),
            ChargedParticleAccelerationFormula chargedParticleAcceleration =>
                ProcessChargedParticleAccelerationQuestion(utterance, chargedParticleAcceleration),
            SemanticWorldModelQuestionFormula semanticQuestion =>
                ProcessSemanticWorldModelQuestion(utterance, semanticQuestion),
            SemanticRelationQueryFormula relationQuery =>
                ProcessRelationQueryQuestion(utterance, relationQuery),
            SemanticRelationSourceQueryFormula relationSourceQuery =>
                ProcessRelationSourceQueryQuestion(utterance, relationSourceQuery),
            MultiItemClassificationFormula classification =>
                ProcessClassificationQuestion(utterance, classification),
            ChoiceQuestionFormula choiceQuestion =>
                ProcessChoiceQuestion(utterance, choiceQuestion),
            DefinitionQuestionFormula definition =>
                ProcessDefinitionQuestion(utterance, definition),
            _ => null
        };
    }

    public LatticeUtteranceResult ProcessClassificationQuestion(
        SemanticUtterance utterance,
        MultiItemClassificationFormula request)
    {
        if (SemanticWorldModelResponder.TryClassify(
            request,
            semanticWorldModel,
            semanticWorldModelReasoner,
            out var semanticMessage,
            out var semanticEvidence))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.QuestionAnswered,
                semanticMessage,
                SemanticFormatter.Format(utterance),
                SupportingEvidence: semanticEvidence);
        }

        if (!MultiItemClassificationResponder.TryRespond(
            request,
            knowledgeBase,
            reasoningEngine,
            out var message,
            out var evidence))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.InformationUnavailable,
                "I don't have enough evidence to classify every item into exactly one requested category.",
                SemanticFormatter.Format(utterance),
                SupportingEvidence: ImmutableArray<LatticeEvidence>.Empty);
        }

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            message,
            SemanticFormatter.Format(utterance),
            SupportingEvidence: evidence);
    }

    public LatticeUtteranceResult ProcessChoiceQuestion(
        SemanticUtterance utterance,
        ChoiceQuestionFormula question)
    {
        if (SemanticWorldModelResponder.TryChoice(
            question,
            semanticWorldModel,
            semanticWorldModelReasoner,
            out var semanticMessage,
            out var semanticEvidence))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.QuestionAnswered,
                semanticMessage,
                SemanticFormatter.Format(utterance),
                SupportingEvidence: semanticEvidence);
        }

        if (!ChoiceQuestionResponder.TryRespond(
            question,
            knowledgeBase,
            reasoningEngine,
            out var message,
            out var evidence))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.InformationUnavailable,
                "I don't have enough evidence to distinguish the available choices.",
                SemanticFormatter.Format(utterance),
                SupportingEvidence: ImmutableArray<LatticeEvidence>.Empty);
        }

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            message,
            SemanticFormatter.Format(utterance),
            SupportingEvidence: evidence);
    }

    public LatticeUtteranceResult ProcessDefinitionQuestion(
        SemanticUtterance utterance,
        DefinitionQuestionFormula definition)
    {
        var requestedConcept = string.Join(
            " ",
            (definition.Modifiers.IsDefaultOrEmpty
                ? ImmutableArray<SemanticIdentifier>.Empty
                : definition.Modifiers)
                .Append(definition.Concept)
                .Select(identifier => identifier.Value));

        var meaning = SemanticFormatter.Format(utterance);

        if (SemanticWorldModelResponder.TryDefinition(
            requestedConcept,
            semanticWorldModel,
            semanticWorldModelReasoner,
            out var semanticMessage,
            out var semanticEvidence))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.QuestionAnswered,
                semanticMessage,
                meaning,
                SupportingEvidence: semanticEvidence);
        }

        if (!ConceptKnowledgeFormatter.TryCreate(knowledgeBase, reasoningEngine, requestedConcept, out var explanation))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.InformationUnavailable,
                $"I don't have structured knowledge about {requestedConcept} in the available knowledge.",
                meaning,
                SupportingEvidence: ImmutableArray<LatticeEvidence>.Empty);
        }

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            explanation!.Message,
            meaning,
            SupportingEvidence: explanation.Evidence);
    }

    public LatticeUtteranceResult ProcessChargedParticleAccelerationQuestion(
        SemanticUtterance utterance,
        ChargedParticleAccelerationFormula question)
    {
        var meaning = SemanticFormatter.Format(utterance);
        if (!SemanticWorldModelResponder.TryRespond(
            question,
            semanticWorldModel,
            semanticWorldModelReasoner,
            out var message,
            out var evidence))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.InformationUnavailable,
                "I don't have enough structured physical data to calculate that final speed.",
                meaning,
                SupportingEvidence: ImmutableArray<LatticeEvidence>.Empty);
        }

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            message,
            meaning,
            SupportingEvidence: evidence);
    }

    public LatticeUtteranceResult ProcessSemanticWorldModelQuestion(
        SemanticUtterance utterance,
        SemanticWorldModelQuestionFormula question)
    {
        var meaning = SemanticFormatter.Format(utterance);
        if (question.Kind == SemanticWorldModelQuestionKind.Clarification)
        {
            var clarificationMessage = $"Which {question.Subject} are you referring to? Please list them, and I'll check each one against {question.OtherSubject}.";
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ClarificationRequired,
                clarificationMessage,
                meaning);
        }

        if (!SemanticWorldModelResponder.TryRespond(
            question,
            semanticWorldModel,
            semanticWorldModelReasoner,
            out var message,
            out var evidence))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.InformationUnavailable,
                "I don't have enough structured semantic knowledge to answer that question.",
                meaning,
                SupportingEvidence: ImmutableArray<LatticeEvidence>.Empty);
        }

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            message,
            meaning,
            SupportingEvidence: evidence);
    }

    public LatticeUtteranceResult ProcessRelationQueryQuestion(
        SemanticUtterance utterance,
        SemanticRelationQueryFormula question)
    {
        var meaning = SemanticFormatter.Format(utterance);
        if (!SemanticWorldModelResponder.TryRespond(
            question,
            semanticWorldModel,
            semanticWorldModelReasoner,
            out var message,
            out var evidence))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.InformationUnavailable,
                "I don't have enough structured semantic knowledge to answer that question.",
                meaning,
                SupportingEvidence: ImmutableArray<LatticeEvidence>.Empty);
        }

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            message,
            meaning,
            SupportingEvidence: evidence);
    }

    public LatticeUtteranceResult ProcessRelationSourceQueryQuestion(
        SemanticUtterance utterance,
        SemanticRelationSourceQueryFormula question)
    {
        var meaning = SemanticFormatter.Format(utterance);
        if (!SemanticWorldModelResponder.TryRespond(
            question,
            semanticWorldModel,
            semanticWorldModelReasoner,
            out var message,
            out var evidence))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.InformationUnavailable,
                "I don't have enough structured semantic knowledge to answer that question.",
                meaning,
                SupportingEvidence: ImmutableArray<LatticeEvidence>.Empty);
        }

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            message,
            meaning,
            SupportingEvidence: evidence);
    }

}
