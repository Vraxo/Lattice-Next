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
    private readonly SessionCallGate gate = new();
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
    private readonly LatticeRuntimeTurnProcessor turnProcessor;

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
        turnProcessor = new LatticeRuntimeTurnProcessor(
            parser,
            semanticWorldModel,
            semanticWorldModelReasoner,
            questionProcessor,
            objectiveWorkflow,
            acceptanceCriteriaWorkflow,
            statementResolver);
    }


    public Guid SessionId { get; } = Guid.NewGuid();

    public ValueTask<LatticeTurnResult> SubmitAsync(
        string input,
        CancellationToken cancellationToken = default) =>
        gate.Execute(
            cancellationToken,
            () => ValueTask.FromResult(turnProcessor.Process(input)),
            () => ValueTask.FromResult(LatticeTurnResult.Rejected("The session has been closed.")));

    public ValueTask<LatticeKnowledgePackResult> LoadKnowledgePackAsync(
        string json,
        CancellationToken cancellationToken = default) =>
        gate.Execute(
            cancellationToken,
            () =>
            {
                if (!knowledgePackLoader.TryLoadAndAdd(
                    json,
                    knowledgeBase,
                    out var pack,
                    out var error))
                {
                    return ValueTask.FromResult(LatticeKnowledgePackResult.Rejected(
                        error ?? "The knowledge pack could not be loaded."));
                }

                loadedPacks.Add(pack!);
                return ValueTask.FromResult(LatticeKnowledgePackResult.Loaded(pack!.Name, pack.ClaimCount));
            },
            () => ValueTask.FromResult(LatticeKnowledgePackResult.Rejected("The session has been closed.")));


    public ValueTask<LatticeCandidateEvidenceResult> AddReviewedCandidateMoneyEvidenceAsync(
        LatticeCandidateMoneyEvidence evidence,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evidence);

        return gate.Execute(
            cancellationToken,
            () => candidateEvidenceRegistrar.AddMoney(evidence),
            () => ValueTask.FromResult(LatticeCandidateEvidenceResult.Rejected("The session has been closed.")));
    }

    public ValueTask<LatticeCandidateEvidenceResult> AddReviewedCandidateAttributeEvidenceAsync(
        LatticeCandidateAttributeEvidence evidence,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evidence);

        return gate.Execute(
            cancellationToken,
            () => candidateEvidenceRegistrar.AddAttribute(evidence),
            () => ValueTask.FromResult(LatticeCandidateEvidenceResult.Rejected("The session has been closed.")));
    }

    public ValueTask AddToolObservationEvidenceAsync(
        ImmutableArray<ToolObservationSemanticEvidence> evidence,
        CancellationToken cancellationToken = default) =>
        gate.Execute(
            cancellationToken,
            () =>
            {
                if (evidence.IsDefaultOrEmpty)
                {
                    return ValueTask.CompletedTask;
                }

                toolObservationEvidenceRegistrar.Add(evidence);
                return ValueTask.CompletedTask;
            },
            () => ValueTask.CompletedTask);

    public ValueTask<ImmutableArray<ToolObservationSemanticEvidence>> GetToolObservationEvidenceAsync(
        string subject,
        string attributeName,
        CancellationToken cancellationToken = default) =>
        gate.Execute(
            cancellationToken,
            () =>
            {
                if (string.IsNullOrWhiteSpace(subject) ||
                    string.IsNullOrWhiteSpace(attributeName))
                {
                    return ValueTask.FromResult(ImmutableArray<ToolObservationSemanticEvidence>.Empty);
                }

                return ValueTask.FromResult(
                    toolObservationEvidenceRegistrar.GetCurrent(subject, attributeName));
            },
            () => ValueTask.FromResult(ImmutableArray<ToolObservationSemanticEvidence>.Empty));

    public ValueTask<LatticeToolObservationAnswer> AnswerToolObservationQuestionAsync(
        string subject,
        string attributeName,
        CancellationToken cancellationToken = default) =>
        gate.Execute(
            cancellationToken,
            () =>
            {
                if (string.IsNullOrWhiteSpace(subject) ||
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
            },
            () => ValueTask.FromResult(LatticeToolObservationQuestionAnswerer.Answer(
                subject ?? string.Empty,
                attributeName ?? string.Empty,
                ImmutableArray<ToolObservationSemanticEvidence>.Empty)));

    public ValueTask<LatticeAcceptanceCriteriaResult> SetAcceptanceCriteriaAsync(
        LatticeAcceptanceCriteriaRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return gate.Execute(
            cancellationToken,
            () =>
            {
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
            },
            () => ValueTask.FromResult(LatticeAcceptanceCriteriaResult.Rejected("The session has been closed.")));
    }

    public ValueTask<LatticeAcceptanceCriteriaResult> AddAcceptanceCriterionVerificationResultsAsync(
        ImmutableArray<AcceptanceCriterionVerificationResult> results,
        CancellationToken cancellationToken = default) =>
        gate.Execute(
            cancellationToken,
            () => ValueTask.FromResult(acceptanceCriteriaWorkflow.TryAddVerificationResults(results, out var error)
                ? LatticeAcceptanceCriteriaResult.Accepted()
                : LatticeAcceptanceCriteriaResult.Rejected(error ?? "The verifier results cannot be recorded.")),
            () => ValueTask.FromResult(LatticeAcceptanceCriteriaResult.Rejected("The session has been closed.")));

    public ValueTask<LatticeSessionStatus> GetStatusAsync(
        CancellationToken cancellationToken = default) =>
        gate.Execute(
            cancellationToken,
            () => ValueTask.FromResult(LatticeSessionStatusProjector.Create(
                knowledgeBase,
                objectiveEvaluator,
                conversationContext,
                loadedPacks,
                activeObjective,
                activeObjectiveSource,
                pendingObjectiveCondition,
                semanticWorldModel,
                acceptanceCriteriaWorkflow,
                toolObservationEvidenceRegistrar)));

    public ValueTask DisposeAsync()
    {
        gate.MarkDisposed();

        return ValueTask.CompletedTask;
    }
}
