using System.Collections.Immutable;
using System.Globalization;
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
    private readonly AcceptanceCriterionEvidenceMapper acceptanceCriterionEvidenceMapper = new();
    private readonly AcceptanceCriteriaEvaluator acceptanceCriteriaEvaluator = new();
    private ImmutableArray<AcceptanceCriterion> acceptanceCriteria = [];
    private ImmutableArray<AcceptanceCriterionEvidenceMapping> acceptanceCriteriaMappings = [];
    private ImmutableArray<AcceptanceCriterionCandidate> acceptanceCriterionCandidates = [];
    private ImmutableArray<AcceptanceCriterionVerificationResult> acceptanceCriterionVerificationResults = [];
    private DateTimeOffset? acceptanceCriteriaConfiguredAtUtc;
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

            if (!TryPrepareAcceptanceCriteria(
                    request,
                    out var criteria,
                    out var mappings,
                    out var error))
            {
                return ValueTask.FromResult(LatticeAcceptanceCriteriaResult.Rejected(
                    error ?? "The acceptance criteria request is invalid."));
            }

            acceptanceCriteria = criteria;
            acceptanceCriteriaMappings = mappings;
            acceptanceCriterionCandidates = [];
            acceptanceCriterionVerificationResults = [];
            acceptanceCriteriaConfiguredAtUtc = DateTimeOffset.UtcNow;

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

            if (results.IsDefault ||
                results.IsEmpty ||
                acceptanceCriteria.IsDefaultOrEmpty ||
                acceptanceCriteriaConfiguredAtUtc is null)
            {
                return ValueTask.FromResult(LatticeAcceptanceCriteriaResult.Rejected(
                    "The verifier results or active acceptance criteria are missing."));
            }

            if (!AcceptanceCriterionVerificationResultParser.TryCombine(
                    acceptanceCriterionVerificationResults,
                    results,
                    out var combined))
            {
                return ValueTask.FromResult(LatticeAcceptanceCriteriaResult.Rejected(
                    "The verifier results contain duplicate claims."));
            }

            if (!AcceptanceCriterionVerificationResultMapper.TryMap(
                    acceptanceCriteria,
                    combined,
                    DateTimeOffset.UtcNow,
                    out _,
                    out var error))
            {
                return ValueTask.FromResult(LatticeAcceptanceCriteriaResult.Rejected(
                    error ?? "The verifier results cannot be associated with the active criteria."));
            }

            acceptanceCriterionVerificationResults = combined;
            return ValueTask.FromResult(LatticeAcceptanceCriteriaResult.Accepted());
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
                AcceptanceCriteriaEvaluation = EvaluateAcceptanceCriteria()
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
            SetAcceptanceCriterionCandidates(genericCriterionCandidates);
            return LatticeTurnResult.Completed(ImmutableArray.Create(generated!));
        }

        if (SemanticGameGenerationResponder.TryGenerate(input, semanticWorldModel, semanticWorldModelReasoner,
                out generated, out var gameCriterionCandidates))
        {
            SetAcceptanceCriterionCandidates(gameCriterionCandidates);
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

    private void SetAcceptanceCriterionCandidates(
        ImmutableArray<AcceptanceCriterionCandidate> candidates)
    {
        acceptanceCriterionCandidates = candidates;
        acceptanceCriteria = candidates
            .Select(candidate => candidate.Criterion)
            .ToImmutableArray();
        acceptanceCriteriaMappings = [];
        acceptanceCriterionVerificationResults = [];
        acceptanceCriteriaConfiguredAtUtc = acceptanceCriteria.IsDefaultOrEmpty
            ? null
            : DateTimeOffset.UtcNow;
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

        if (parsedUtterance.Kind == UtteranceKind.Question &&
            parsedUtterance.Meaning is EnumerationRemainderQuestionFormula enumerationRemainder)
        {
            return questionProcessor.ProcessEnumerationRemainderQuestion(parsedUtterance, enumerationRemainder);
        }

        if (parsedUtterance.Kind == UtteranceKind.Question &&
            parsedUtterance.Meaning is ChargedParticleAccelerationFormula chargedParticleAcceleration)
        {
            return questionProcessor.ProcessChargedParticleAccelerationQuestion(parsedUtterance, chargedParticleAcceleration);
        }

        if (parsedUtterance.Kind == UtteranceKind.Question &&
            parsedUtterance.Meaning is SemanticWorldModelQuestionFormula semanticQuestion)
        {
            return questionProcessor.ProcessSemanticWorldModelQuestion(parsedUtterance, semanticQuestion);
        }

        if (parsedUtterance.Kind == UtteranceKind.Question &&
            parsedUtterance.Meaning is SemanticRelationQueryFormula relationQuery)
        {
            return questionProcessor.ProcessRelationQueryQuestion(parsedUtterance, relationQuery);
        }

        if (parsedUtterance.Kind == UtteranceKind.Question &&
            parsedUtterance.Meaning is SemanticRelationSourceQueryFormula relationSourceQuery)
        {
            return questionProcessor.ProcessRelationSourceQueryQuestion(parsedUtterance, relationSourceQuery);
        }

        if (parsedUtterance.Kind == UtteranceKind.Question &&
            parsedUtterance.Meaning is MultiItemClassificationFormula classification)
        {
            return questionProcessor.ProcessClassificationQuestion(parsedUtterance, classification);
        }

        if (parsedUtterance.Kind == UtteranceKind.Question &&
            parsedUtterance.Meaning is ChoiceQuestionFormula choiceQuestion)
        {
            return questionProcessor.ProcessChoiceQuestion(parsedUtterance, choiceQuestion);
        }

        if (parsedUtterance.Kind == UtteranceKind.Question &&
            parsedUtterance.Meaning is DefinitionQuestionFormula definition)
        {
            return questionProcessor.ProcessDefinitionQuestion(parsedUtterance, definition);
        }

        if (parsedUtterance.Kind == UtteranceKind.ObjectiveCandidateInformation &&
            parsedUtterance.Meaning is ObjectiveCandidateInformationFormula candidateInformation)
        {
            return objectiveWorkflow.ProcessCandidateInformation(
                parsedUtterance,
                candidateInformation,
                deferObjectiveEvaluation);
        }

        if (parsedUtterance.Kind == UtteranceKind.ObjectiveInformation &&
            parsedUtterance.Meaning is ObjectiveInformationFormula information)
        {
            return objectiveWorkflow.ProcessInformation(
                parsedUtterance,
                information,
                deferObjectiveEvaluation);
        }

        if (parsedUtterance.Kind == UtteranceKind.ObjectiveConditionUpdate &&
            parsedUtterance.Meaning is ObjectiveConditionUpdateFormula conditionUpdate)
        {
            return objectiveWorkflow.ProcessConditionUpdates(
                parsedUtterance,
                conditionUpdate,
                deferObjectiveEvaluation);
        }

        if (parsedUtterance.Kind == UtteranceKind.Objective &&
            parsedUtterance.Meaning is ObjectiveFormula objective)
        {
            activeObjective = objective;
            activeObjectiveSource = parsedUtterance.SourceText;
            pendingObjectiveCondition = ObjectiveConversationWorkflow.FindPendingCondition(objective);

            if (pendingObjectiveCondition is not null)
            {
                return new LatticeUtteranceResult(
                    LatticeUtteranceResultKind.ClarificationRequired,
                    pendingObjectiveCondition.MissingValuePrompt ??
                        $"What value should I use for {pendingObjectiveCondition.Name}?",
                    SemanticFormatter.Format(parsedUtterance));
            }

            var message = objectiveWorkflow.AppendObjectiveEvaluation(
                $"I've retained this objective: {objective.Goal}.",
                objective,
                includeMessage: false);

            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.ObjectiveReceived,
                message,
                SemanticFormatter.Format(parsedUtterance));
        }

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
            membershipQuery.Arguments[0] is IndividualTerm individual &&
            SemanticWorldModelResponder.TryAskMembership(
                individual.Identifier.Value,
                membershipQuery.Predicate.Value,
                semanticWorldModel,
                semanticWorldModelReasoner,
                out var membershipEvidence))
        {
            conversationContext.Observe(utterance);
            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.QuestionAnswered,
                Meaning: SemanticFormatter.Format(utterance),
                TruthValue: LatticeTruthValue.True,
                SupportingEvidence: membershipEvidence);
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


    private static bool TryPrepareAcceptanceCriteria(
        LatticeAcceptanceCriteriaRequest request,
        out ImmutableArray<AcceptanceCriterion> criteria,
        out ImmutableArray<AcceptanceCriterionEvidenceMapping> mappings,
        out string? error)
    {
        criteria = [];
        mappings = [];
        error = null;

        if (request.Criteria.IsDefault || request.Mappings.IsDefault)
        {
            error = "Criteria and mappings must both be supplied.";
            return false;
        }

        if (request.Criteria.Length > 64 || request.Mappings.Length > 256)
        {
            error = "The request exceeds the acceptance criteria or mapping limit.";
            return false;
        }

        if (request.Criteria.Any(item =>
                item is null ||
                string.IsNullOrWhiteSpace(item.Id) ||
                item.Id.Length > 64 ||
                string.IsNullOrWhiteSpace(item.Description) ||
                item.Description.Length > 512 ||
                !AcceptanceCriterionKindParser.TryParse(item.Kind, out _)))
        {
            error = "Every criterion needs a bounded ID and description.";
            return false;
        }

        var criterionIds = request.Criteria
            .Select(item => item.Id)
            .ToHashSet(StringComparer.Ordinal);

        if (criterionIds.Count != request.Criteria.Length)
        {
            error = "Criterion IDs must be unique.";
            return false;
        }

        var coreMappings = ImmutableArray.CreateBuilder<AcceptanceCriterionEvidenceMapping>();

        foreach (var mapping in request.Mappings)
        {
            if (mapping is null ||
                string.IsNullOrWhiteSpace(mapping.CriterionId) ||
                !criterionIds.Contains(mapping.CriterionId) ||
                string.IsNullOrWhiteSpace(mapping.ToolId) ||
                mapping.ToolId.Length > 128 ||
                string.IsNullOrWhiteSpace(mapping.AttributeName) ||
                mapping.AttributeName.Length > 64 ||
                mapping.SatisfiedValue is null ||
                mapping.FailedValue is null ||
                !mapping.SatisfiedValue.TryGetValue(out var satisfiedValue) ||
                !mapping.FailedValue.TryGetValue(out var failedValue) ||
                Equals(satisfiedValue, failedValue))
            {
                error = "Every mapping must reference a known criterion and define distinct supported values.";
                return false;
            }

            object? partialValue = null;
            if (mapping.PartialValue is not null &&
                (!mapping.PartialValue.TryGetValue(out partialValue) ||
                 Equals(partialValue, satisfiedValue) ||
                 Equals(partialValue, failedValue)))
            {
                error = "Partial values must be supported and distinct from satisfied and failed values.";
                return false;
            }

            coreMappings.Add(new AcceptanceCriterionEvidenceMapping(
                mapping.CriterionId,
                mapping.ToolId,
                mapping.AttributeName,
                satisfiedValue!,
                failedValue!,
                partialValue));
        }

        criteria = request.Criteria
            .Select(item =>
            {
                AcceptanceCriterionKindParser.TryParse(item.Kind, out var kind);
                return new AcceptanceCriterion(item.Id, item.Description, item.IsRequired, kind);
            })
            .ToImmutableArray();
        mappings = coreMappings.ToImmutable();
        return true;
    }

    private LatticeAcceptanceCriteriaEvaluation? EvaluateAcceptanceCriteria()
    {
        if (acceptanceCriteria.IsDefaultOrEmpty ||
            acceptanceCriteriaConfiguredAtUtc is not { } configuredAtUtc)
        {
            return null;
        }

        var now = DateTimeOffset.UtcNow;
        var observations = toolObservationEvidenceRegistrar.GetCurrentAll()
            .Where(item => item.RetrievedAt >= configuredAtUtc)
            .ToImmutableArray();
        var mappedEvidence = acceptanceCriterionEvidenceMapper.Map(
            acceptanceCriteria,
            acceptanceCriteriaMappings,
            observations,
            now);
        AcceptanceCriterionVerificationResultMapper.TryMap(
            acceptanceCriteria,
            acceptanceCriterionVerificationResults,
            now,
            out var verifierEvidence,
            out _);
        var evidence = mappedEvidence.AddRange(verifierEvidence);
        var evaluation = acceptanceCriteriaEvaluator.Evaluate(
            acceptanceCriteria,
            evidence,
            now);

        var candidatesByCriterionId = acceptanceCriterionCandidates
            .ToDictionary(item => item.Criterion.Id, StringComparer.Ordinal);

        return new LatticeAcceptanceCriteriaEvaluation(
            evaluation.GoalStatus.ToString(),
            evaluation.Criteria.Select(item =>
            {
                candidatesByCriterionId.TryGetValue(item.Criterion.Id, out var candidate);
                return new LatticeAcceptanceCriterionAssessment(
                    item.Criterion.Id,
                    item.Criterion.Description,
                    item.Criterion.IsRequired,
                    item.Status.ToString(),
                    item.Evidence.Select(source => new LatticeAcceptanceCriterionEvidence(
                        source.ToolId,
                        source.ToolCallId,
                        source.Outcome.ToString(),
                        source.ObservedAt,
                        source.FreshUntil))
                        .ToImmutableArray(),
                    candidate?.SourceConceptId,
                    candidate?.SourceRelation,
                    candidate?.SourceRequirementPath,
                    candidate?.SourceRequirementType,
                    AcceptanceCriterionKindParser.ToContractValue(item.Criterion.Kind));
            }).ToImmutableArray())
        {
            VerificationResults = acceptanceCriterionVerificationResults
                .Select(result => new LatticeAcceptanceCriterionVerificationResult(
                    result.CriterionId,
                    result.VerifierId,
                    result.ResultKind.ToString(),
                    result.Outcome.ToString(),
                    result.ToolId,
                    result.ToolCallId,
                    result.ObservedAt,
                    result.FreshUntil,
                    AcceptanceCriterionKindParser.ToContractValue(result.CriterionKind)))
                .ToImmutableArray()
        };
    }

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
