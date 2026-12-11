using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>
/// Resolves references, stores assertions, and answers the questions the reasoning engine can settle. It owns
/// the conversation context and the knowledge base, so the session only forwards an utterance here.
/// </summary>
/// <remarks>
/// Lives beside <see cref="LatticeRuntimeSession"/> rather than inside it so that the session keeps only the
/// routing decisions and the public surface.
/// </remarks>
internal sealed class LatticeStatementResolver
{
    private readonly ConversationContext conversationContext;
    private readonly KnowledgeBase knowledgeBase;
    private readonly ReasoningEngine reasoningEngine;
    private readonly SemanticWorldModel semanticWorldModel;
    private readonly SemanticWorldModelReasoner semanticWorldModelReasoner;

    public LatticeStatementResolver(
        ConversationContext conversationContext,
        KnowledgeBase knowledgeBase,
        ReasoningEngine reasoningEngine,
        SemanticWorldModel semanticWorldModel,
        SemanticWorldModelReasoner semanticWorldModelReasoner)
    {
        this.conversationContext = conversationContext;
        this.knowledgeBase = knowledgeBase;
        this.reasoningEngine = reasoningEngine;
        this.semanticWorldModel = semanticWorldModel;
        this.semanticWorldModelReasoner = semanticWorldModelReasoner;
    }

    /// <summary>Resolves the utterance and either stores it as a statement or answers it as a question.</summary>
    public LatticeUtteranceResult Resolve(SemanticUtterance parsedUtterance)
    {
        var resolution = conversationContext.Resolve(parsedUtterance);

        if (!resolution.IsSuccess)
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ClarificationRequired,
                GetClarificationMessage(resolution.Status),
                ReferenceStatus: resolution.Status switch
                {
                    ReferenceResolutionStatus.MissingReferent =>
                        LatticeReferenceStatus.MissingReferent,
                    ReferenceResolutionStatus.AmbiguousReferent =>
                        LatticeReferenceStatus.AmbiguousReferent,
                    _ => null
                });
        }

        var utterance = resolution.Utterance!;

        if (utterance.Kind == UtteranceKind.Assertion)
        {
            if (!knowledgeBase.TryAdd(utterance, out var kind, out var error))
            {
                return new LatticeUtteranceResult(
                    LatticeUtteranceResultKind.StatementRejected,
                    error ?? "The statement could not be stored.",
                    SemanticFormatter.Format(utterance));
            }

            conversationContext.Observe(utterance);

            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.StatementStored,
                Meaning: SemanticFormatter.Format(utterance),
                EntryKind: kind switch
                {
                    KnowledgeEntryKind.Fact => LatticeKnowledgeEntryKind.Fact,
                    KnowledgeEntryKind.Rule => LatticeKnowledgeEntryKind.Rule,
                    _ => null
                });
        }

        if (utterance.Meaning is PredicateApplication membershipQuery &&
            membershipQuery.Arguments.Length == 1 &&
            membershipQuery.Arguments[0] is IndividualTerm individual)
        {
            var meaning = SemanticFormatter.Format(utterance);
            var candidates = new List<(string ResponderId, LatticeUtteranceResult Response)>();

            if (SemanticWorldModelResponder.TryAskMembership(
                    individual.Identifier.Value,
                    membershipQuery.Predicate.Value,
                    semanticWorldModel,
                    semanticWorldModelReasoner,
                    out var membershipEvidence))
            {
                candidates.Add((
                    "semantic-world-model",
                    new LatticeUtteranceResult(
                        LatticeUtteranceResultKind.QuestionAnswered,
                        Meaning: meaning,
                        TruthValue: LatticeTruthValue.True,
                        SupportingEvidence: membershipEvidence)));
            }

            var knowledgeAnswer = reasoningEngine.Ask(knowledgeBase, membershipQuery);
            candidates.Add((
                "session-knowledge-base",
                new LatticeUtteranceResult(
                    LatticeUtteranceResultKind.QuestionAnswered,
                    Meaning: meaning,
                    TruthValue: MapTruthValue(knowledgeAnswer.TruthValue),
                    SupportingEvidence: knowledgeAnswer.Proofs
                        .Select(LatticeRuntimeSessionObjectiveMapper.MapEvidence)
                        .ToImmutableArray(),
                    OpposingEvidence: knowledgeAnswer.ContradictingProofs
                        .Select(LatticeRuntimeSessionObjectiveMapper.MapEvidence)
                        .ToImmutableArray())));

            if (!LatticeResponseArbitrator.TryArbitrateTruthQuestion(
                    meaning,
                    candidates,
                    out var response,
                    out _))
            {
                return new LatticeUtteranceResult(
                    LatticeUtteranceResultKind.InformationUnavailable,
                    "I couldn't reconcile the available evidence for this question.",
                    meaning);
            }

            conversationContext.Observe(utterance);
            return response!;
        }

        var answer = utterance.Meaning switch
        {
            PredicateApplication predicateQuery =>
                reasoningEngine.Ask(knowledgeBase, predicateQuery),
            Negation negatedQuery =>
                reasoningEngine.Ask(knowledgeBase, negatedQuery),
            ExistentialQuantification existentialQuery =>
                reasoningEngine.Ask(knowledgeBase, existentialQuery),
            UniversalQuantification universalQuery =>
                reasoningEngine.Ask(knowledgeBase, universalQuery),
            _ => null
        };

        if (answer is null)
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.UnsupportedQuestion,
                "Unsupported question form.",
                SemanticFormatter.Format(utterance));
        }

        conversationContext.Observe(utterance);

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            Meaning: SemanticFormatter.Format(utterance),
            TruthValue: answer.TruthValue switch
            {
                TruthValue.True => LatticeTruthValue.True,
                TruthValue.False => LatticeTruthValue.False,
                TruthValue.Both => LatticeTruthValue.Both,
                _ => LatticeTruthValue.Unknown
            },
            SupportingEvidence: answer.Proofs.Select(LatticeRuntimeSessionObjectiveMapper.MapEvidence).ToImmutableArray(),
            OpposingEvidence: answer.ContradictingProofs.Select(LatticeRuntimeSessionObjectiveMapper.MapEvidence).ToImmutableArray());
    }

    private static LatticeTruthValue MapTruthValue(TruthValue truthValue) =>
        truthValue switch
        {
            TruthValue.True => LatticeTruthValue.True,
            TruthValue.False => LatticeTruthValue.False,
            TruthValue.Both => LatticeTruthValue.Both,
            _ => LatticeTruthValue.Unknown
        };

    private static string GetClarificationMessage(ReferenceResolutionStatus status) =>
        status switch
        {
            ReferenceResolutionStatus.MissingReferent =>
                "I don't know who 'it' refers to yet. Please name the individual.",
            ReferenceResolutionStatus.AmbiguousReferent =>
                "More than one individual is known. Which one do you mean by 'it'? Please name them.",
            _ => "I couldn't resolve that reference. Please name the individual."
        };
}
