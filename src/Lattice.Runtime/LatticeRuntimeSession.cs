using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Intelligence;
using Lattice.Core.Language;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;
using Lattice.Core.Tools;
using Lattice.Core.Verification;

namespace Lattice.Runtime;

internal sealed class LatticeRuntimeSession : ILatticeSession, ILatticeToolObservationEvidenceSession, ILatticeAcceptanceCriterionVerificationSession
{
    private readonly object gate = new();
    private readonly LceParser parser = new();
    private readonly ConversationContext conversationContext = new();
    private readonly KnowledgeBase knowledgeBase = new();
    private readonly KnowledgePackLoader knowledgePackLoader = new();
    private readonly ReasoningEngine reasoningEngine = new();
    private readonly ObjectiveEvaluator objectiveEvaluator = new();
    private static readonly Lazy<SemanticWorldModel> SharedSemanticWorldModel = new(
        SemanticWorldModelResourceLoader.Load,
        LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<SemanticWorldModelReasoner> SharedSemanticWorldModelReasoner = new(
        () => new SemanticWorldModelReasoner(SharedSemanticWorldModel.Value),
        LazyThreadSafetyMode.ExecutionAndPublication);
    private readonly SemanticWorldModel semanticWorldModel;
    private readonly SemanticWorldModelReasoner semanticWorldModelReasoner;
    private readonly List<KnowledgePack> loadedPacks = [];
    private ObjectiveFormula? activeObjective;
    private string? activeObjectiveSource;
    private ObjectiveCondition? pendingObjectiveCondition;
    private readonly ObjectiveConversationWorkflow objectiveWorkflow;
    private readonly LatticeRuntimeQuestionProcessor questionProcessor;
    private readonly ReviewedCandidateEvidenceRegistrar candidateEvidenceRegistrar;
    private readonly ToolObservationSemanticEvidenceRegistrar toolObservationEvidenceRegistrar;
    private readonly AcceptanceCriteriaWorkflow acceptanceCriteriaWorkflow = new();
    private readonly LatticeStatementResolver statementResolver;
    private bool isDisposed;

    public LatticeRuntimeSession()
    {
        objectiveWorkflow = new ObjectiveConversationWorkflow(
            knowledgeBase,
            objectiveEvaluator,
            () => activeObjective,
            value => activeObjective = value,
            () => activeObjectiveSource,
            value => activeObjectiveSource = value,
            () => pendingObjectiveCondition,
            value => pendingObjectiveCondition = value);
        semanticWorldModel = SharedSemanticWorldModel.Value;
        semanticWorldModelReasoner = SharedSemanticWorldModelReasoner.Value;
        questionProcessor = new LatticeRuntimeQuestionProcessor(
            knowledgeBase,
            reasoningEngine,
            semanticWorldModel,
            semanticWorldModelReasoner);
        candidateEvidenceRegistrar = new ReviewedCandidateEvidenceRegistrar(
            knowledgeBase,
            objectiveEvaluator,
            () => activeObjective);
        toolObservationEvidenceRegistrar = new ToolObservationSemanticEvidenceRegistrar(
            knowledgeBase,
            objectiveEvaluator,
            () => activeObjective);
        statementResolver = new LatticeStatementResolver(
            conversationContext,
            knowledgeBase,
            reasoningEngine,
            semanticWorldModel,
            semanticWorldModelReasoner);
    }


    public Guid SessionId { get; } = Guid.NewGuid();

    public ValueTask<LatticeTurnResult> SubmitAsync(
        string input,
        CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (isDisposed)
            {
                return ValueTask.FromResult(
                    LatticeTurnResult.Rejected("The session has been closed."));
            }

            return ValueTask.FromResult(Process(input));
        }
    }

    public ValueTask<LatticeKnowledgePackResult> LoadKnowledgePackAsync(
        string json,
        CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (isDisposed)
            {
                return ValueTask.FromResult(
                    LatticeKnowledgePackResult.Rejected("The session has been closed."));
            }

            if (!knowledgePackLoader.TryLoadAndAdd(
                json,
                knowledgeBase,
                out var pack,
                out var error))
            {
                return ValueTask.FromResult(
                    LatticeKnowledgePackResult.Rejected(
                        error ?? "The knowledge pack could not be loaded."));
            }

            loadedPacks.Add(pack!);
            return ValueTask.FromResult(
                LatticeKnowledgePackResult.Loaded(pack!.Name, pack.ClaimCount));
        }
    }


    public ValueTask<LatticeCandidateEvidenceResult> AddReviewedCandidateMoneyEvidenceAsync(
        LatticeCandidateMoneyEvidence evidence,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evidence);

        lock (gate)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (isDisposed)
            {
                return ValueTask.FromResult(
                    LatticeCandidateEvidenceResult.Rejected("The session has been closed."));
            }

            return candidateEvidenceRegistrar.AddMoney(evidence);
        }
    }

    public ValueTask<LatticeCandidateEvidenceResult> AddReviewedCandidateAttributeEvidenceAsync(
        LatticeCandidateAttributeEvidence evidence,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evidence);

        lock (gate)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (isDisposed)
            {
                return ValueTask.FromResult(
                    LatticeCandidateEvidenceResult.Rejected("The session has been closed."));
            }

            return candidateEvidenceRegistrar.AddAttribute(evidence);
        }
    }

    public ValueTask AddToolObservationEvidenceAsync(
        ImmutableArray<ToolObservationSemanticEvidence> evidence,
        CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (isDisposed || evidence.IsDefaultOrEmpty)
            {
                return ValueTask.CompletedTask;
            }

            toolObservationEvidenceRegistrar.Add(evidence);
            return ValueTask.CompletedTask;
        }
    }

    public ValueTask<ImmutableArray<ToolObservationSemanticEvidence>> GetToolObservationEvidenceAsync(
        string subject,
        string attributeName,
        CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (isDisposed ||
                string.IsNullOrWhiteSpace(subject) ||
                string.IsNullOrWhiteSpace(attributeName))
            {
                return ValueTask.FromResult(ImmutableArray<ToolObservationSemanticEvidence>.Empty);
            }

            return ValueTask.FromResult(
                toolObservationEvidenceRegistrar.GetCurrent(subject, attributeName));
        }
    }

    public ValueTask<LatticeToolObservationAnswer> AnswerToolObservationQuestionAsync(
        string subject,
        string attributeName,
        CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (isDisposed ||
                string.IsNullOrWhiteSpace(subject) ||
                string.IsNullOrWhiteSpace(attributeName))
            {
                return ValueTask.FromResult(LatticeToolObservationQuestionAnswerer.Answer(
                    subject ?? string.Empty,
                    attributeName ?? string.Empty,
                    ImmutableArray<ToolObservationSemanticEvidence>.Empty));
            }

            return ValueTask.FromResult(LatticeToolObservationQuestionAnswerer.Answer(
                subject,
                attributeName,
                toolObservationEvidenceRegistrar.GetCurrent(subject, attributeName)));
        }
    }

    public ValueTask<LatticeAcceptanceCriteriaResult> SetAcceptanceCriteriaAsync(
        LatticeAcceptanceCriteriaRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        lock (gate)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (isDisposed)
            {
                return ValueTask.FromResult(
                    LatticeAcceptanceCriteriaResult.Rejected("The session has been closed."));
            }

            if (!AcceptanceCriteriaWorkflow.TryPrepare(
                    request,
                    out var criteria,
                    out var mappings,
                    out var error))
            {
                return ValueTask.FromResult(LatticeAcceptanceCriteriaResult.Rejected(
                    error ?? "The acceptance criteria request is invalid."));
            }

            acceptanceCriteriaWorkflow.Configure(criteria, mappings);
            return ValueTask.FromResult(LatticeAcceptanceCriteriaResult.Accepted());
        }
    }

    public ValueTask<LatticeAcceptanceCriteriaResult> AddAcceptanceCriterionVerificationResultsAsync(
        ImmutableArray<AcceptanceCriterionVerificationResult> results,
        CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (isDisposed)
            {
                return ValueTask.FromResult(
                    LatticeAcceptanceCriteriaResult.Rejected("The session has been closed."));
            }

            return ValueTask.FromResult(acceptanceCriteriaWorkflow.TryAddVerificationResults(results, out var error)
                ? LatticeAcceptanceCriteriaResult.Accepted()
                : LatticeAcceptanceCriteriaResult.Rejected(error ?? "The verifier results cannot be recorded."));
        }
    }

    public ValueTask<LatticeSessionStatus> GetStatusAsync(
        CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var evaluation = activeObjective is null
                ? null
                : objectiveEvaluator.Evaluate(activeObjective, knowledgeBase);

            return ValueTask.FromResult(new LatticeSessionStatus(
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
            });
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (gate)
        {
            isDisposed = true;
        }

        return ValueTask.CompletedTask;
    }

    private LatticeTurnResult Process(string input)
    {
        if (KnowledgeDrivenGenerationResponder.TryGenerate(input, out var generated, out var genericCriterionCandidates))
        {
            acceptanceCriteriaWorkflow.SetCandidates(genericCriterionCandidates);
            return LatticeTurnResult.Completed(ImmutableArray.Create(generated!));
        }

        if (SemanticGameGenerationResponder.TryGenerate(input, semanticWorldModel, semanticWorldModelReasoner,
                out generated, out var gameCriterionCandidates))
        {
            acceptanceCriteriaWorkflow.SetCandidates(gameCriterionCandidates);
            return LatticeTurnResult.Completed(ImmutableArray.Create(generated!));
        }

        var parseResult = parser.ParseText(input);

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
        if (parsedUtterance.Kind == UtteranceKind.TaskRequest &&
            parsedUtterance.Meaning is TaskRequestFormula taskRequest)
        {
            return ProcessTaskRequest(parsedUtterance, taskRequest);
        }

        if (questionProcessor.TryDispatch(parsedUtterance) is { } dispatched)
        {
            return dispatched;
        }

        if (objectiveWorkflow.TryProcess(parsedUtterance, deferObjectiveEvaluation) is { } objectiveResult)
        {
            return objectiveResult;
        }

        return statementResolver.Resolve(parsedUtterance);
    }

    private LatticeUtteranceResult ProcessTaskRequest(
        SemanticUtterance utterance,
        TaskRequestFormula request)
    {
        if (!TaskRequestResponder.TryRespond(
            request,
            semanticWorldModel,
            semanticWorldModelReasoner,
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
