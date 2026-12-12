using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Intelligence;
using Lattice.Core.Language;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>
/// Runs one turn of a session: generation fast paths first, then the parser, then each utterance in
/// order, deferring objective evaluation when a later utterance updates the objective. This ordering
/// is the behaviour; it is the only reason this type changes.
/// </summary>
internal sealed class LatticeRuntimeTurnProcessor
{
    private readonly LceParser parser;
    private readonly SemanticWorldModel semanticWorldModel;
    private readonly SemanticWorldModelReasoner semanticWorldModelReasoner;
    private readonly LatticeRuntimeQuestionProcessor questionProcessor;
    private readonly ObjectiveConversationWorkflow objectiveWorkflow;
    private readonly AcceptanceCriteriaWorkflow acceptanceCriteriaWorkflow;
    private readonly LatticeStatementResolver statementResolver;

    public LatticeRuntimeTurnProcessor(
        LceParser parser,
        SemanticWorldModel semanticWorldModel,
        SemanticWorldModelReasoner semanticWorldModelReasoner,
        LatticeRuntimeQuestionProcessor questionProcessor,
        ObjectiveConversationWorkflow objectiveWorkflow,
        AcceptanceCriteriaWorkflow acceptanceCriteriaWorkflow,
        LatticeStatementResolver statementResolver)
    {
        this.parser = parser;
        this.semanticWorldModel = semanticWorldModel;
        this.semanticWorldModelReasoner = semanticWorldModelReasoner;
        this.questionProcessor = questionProcessor;
        this.objectiveWorkflow = objectiveWorkflow;
        this.acceptanceCriteriaWorkflow = acceptanceCriteriaWorkflow;
        this.statementResolver = statementResolver;
    }

    internal LatticeTurnResult Process(string input)
    {
        if (KnowledgeDrivenGenerationResponder.TryGenerate(input, out var generated, out var genericCriterionCandidates))
        {
            this.acceptanceCriteriaWorkflow.SetCandidates(genericCriterionCandidates);
            return LatticeTurnResult.Completed(ImmutableArray.Create(generated!));
        }

        if (SemanticGameGenerationResponder.TryGenerate(input, this.semanticWorldModel, this.semanticWorldModelReasoner,
                out generated, out var gameCriterionCandidates))
        {
            this.acceptanceCriteriaWorkflow.SetCandidates(gameCriterionCandidates);
            return LatticeTurnResult.Completed(ImmutableArray.Create(generated!));
        }

        var parseResult = this.parser.ParseText(input);

        if (!parseResult.IsSuccess)
        {
            return LatticeTurnResult.Rejected(
                parseResult.Error ?? "Input could not be parsed.");
        }

        var results = ImmutableArray.CreateBuilder<LatticeUtteranceResult>(
            parseResult.Utterances.Length);

        for (var index = 0; index < parseResult.Utterances.Length; index++)
        {
            var parsedUtterance = parseResult.Utterances[index];
            var deferObjectiveEvaluation = parseResult.Utterances
                .Skip(index + 1)
                .Any(IsObjectiveUpdate);

            results.Add(ProcessUtterance(parsedUtterance, deferObjectiveEvaluation));
        }

        return LatticeTurnResult.Completed(results.ToImmutable());
    }

    private static bool IsObjectiveUpdate(SemanticUtterance utterance) =>
        utterance.Kind is UtteranceKind.ObjectiveCandidateInformation
            or UtteranceKind.ObjectiveInformation
            or UtteranceKind.ObjectiveConditionUpdate;

    private LatticeUtteranceResult ProcessUtterance(
        SemanticUtterance parsedUtterance,
        bool deferObjectiveEvaluation)
    {
        if (parsedUtterance.Kind == UtteranceKind.CommunicativeAct &&
            parsedUtterance.Meaning is CommunicativeActFormula communicativeAct)
        {
            var responseAct = DialogueResponsePlanner.CreateResponse(communicativeAct);
            var responseUtterance = parsedUtterance with { Meaning = responseAct };

            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.TaskCompleted,
                EnglishCommunicativeActRealizer.Realize(responseAct),
                SemanticFormatter.Format(responseUtterance));
        }

        if (parsedUtterance.Kind == UtteranceKind.TaskRequest &&
            parsedUtterance.Meaning is TaskRequestFormula taskRequest)
        {
            return ProcessTaskRequest(parsedUtterance, taskRequest);
        }

        if (this.questionProcessor.TryDispatch(parsedUtterance) is { } dispatched)
        {
            return dispatched;
        }

        if (this.objectiveWorkflow.TryProcess(parsedUtterance, deferObjectiveEvaluation) is { } objectiveResult)
        {
            return objectiveResult;
        }

        return this.statementResolver.Resolve(parsedUtterance);
    }

    private LatticeUtteranceResult ProcessTaskRequest(
        SemanticUtterance utterance,
        TaskRequestFormula request)
    {
        if (!TaskRequestResponder.TryRespond(
            request,
            this.semanticWorldModel,
            this.semanticWorldModelReasoner,
            out var message,
            out var evidence,
            out var generatedArtifact))
        {
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.InformationUnavailable,
                "I don't have enough structured knowledge to complete this request.",
                SemanticFormatter.Format(utterance));
        }

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.TaskCompleted,
            message,
            SemanticFormatter.Format(utterance),
            SupportingEvidence: evidence.IsDefault
                ? ImmutableArray<LatticeEvidence>.Empty
                : evidence,
            OpposingEvidence: ImmutableArray<LatticeEvidence>.Empty)
        {
            GeneratedArtifact = generatedArtifact
        };
    }
}
