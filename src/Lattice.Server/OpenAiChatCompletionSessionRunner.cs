using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Intelligence;
using Lattice.Core.Verification;
using Lattice.Core.Tools;
using Lattice.Runtime;

namespace Lattice.Server;

internal static class OpenAiChatCompletionSessionRunner
{
    internal static async Task<OpenAiChatCompletionExecution> RunAsync(
        OpenAiChatCompletionRequest request,
        List<OpenAiChatMessage> messages,
        LatticeSessionRegistry sessions,
        LatticeServerToolRegistry tools,
        ConversationContext conversationContext,
        OpenAiToolContinuation? continuedToolCall,
        CancellationToken cancellationToken)
    {
        string? completedToolReasoning = continuedToolCall is null
            ? null
            : OpenAiCompletionFormatter.FormatConsumedToolResultTrace(
                continuedToolCall.ConsumedFunctionNames);
        string? completedToolContent = continuedToolCall is null
            ? null
            : continuedToolCall.Content ?? string.Empty;
        await using var session = await sessions.CreateAsync(cancellationToken);
        LatticeTurnResult? lastTurn = null;
        var latestUserIndex = messages.FindLastIndex(message =>
            string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(message.GetText()));

        var replayLatestUser = continuedToolCall is not null && request.Lattice is null;

        if (continuedToolCall is not null && request.Lattice is not null)
        {
            var configured = await session.SetAcceptanceCriteriaAsync(
                request.Lattice,
                cancellationToken);

            if (!configured.IsSuccess)
            {
                return OpenAiChatCompletionExecution.Failed(
                    configured.Error ?? "The acceptance criteria request is invalid.");
            }
        }

        for (var messageIndex = 0; messageIndex < messages.Count; messageIndex++)
        {
            var message = messages[messageIndex];

            if (continuedToolCall is not null &&
                (messageIndex < latestUserIndex ||
                 (messageIndex == latestUserIndex && !replayLatestUser) ||
                 (messageIndex != latestUserIndex &&
                  !string.Equals(message.Role, "tool", StringComparison.OrdinalIgnoreCase))))
            {
                continue;
            }

            if (string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase))
            {
                var userInput = message.GetText();

                if (string.IsNullOrWhiteSpace(userInput))
                {
                    continue;
                }

                if (continuedToolCall is null &&
                    messageIndex == latestUserIndex &&
                    request.Lattice is not null)
                {
                    var configured = await session.SetAcceptanceCriteriaAsync(
                        request.Lattice,
                        cancellationToken);

                    if (!configured.IsSuccess)
                    {
                        return OpenAiChatCompletionExecution.Failed(
                            configured.Error ?? "The acceptance criteria request is invalid.");
                    }
                }

                lastTurn = await session.SubmitAsync(userInput, cancellationToken);

                if (!lastTurn.IsSuccess)
                {
                    if (continuedToolCall is null)
                    {
                        break;
                    }

                    continue;
                }

                continue;
            }

            if (!string.Equals(message.Role, "tool", StringComparison.OrdinalIgnoreCase) ||
                session is not ILatticeToolObservationEvidenceSession evidenceSession)
            {
                continue;
            }

            var observation = conversationContext.ToolObservations.FirstOrDefault(item =>
                string.Equals(item.ToolCallId, message.ToolCallId, StringComparison.Ordinal));

            if (observation is null)
            {
                continue;
            }

            var descriptor = tools.GetDescriptor(observation.ToolId);
            if (descriptor is null)
            {
                continue;
            }

            if (messageIndex > latestUserIndex &&
                !descriptor.VerificationCapabilities.IsDefaultOrEmpty)
            {
                var activeEvaluation = (await session.GetStatusAsync(cancellationToken)).AcceptanceCriteriaEvaluation;
                var activeCriteria = GetActiveCriteria(activeEvaluation);
                var observedAtUtc = DateTimeOffset.UtcNow;
                if (!activeCriteria.IsDefaultOrEmpty &&
                    AcceptanceCriterionVerificationResultParser.TryCreate(
                        observation,
                        descriptor,
                        activeCriteria,
                        observedAtUtc,
                        DateTimeOffset.UtcNow,
                        out var claims) &&
                    !claims.IsDefaultOrEmpty)
                {
                    if (session is not ILatticeAcceptanceCriterionVerificationSession verificationSession)
                    {
                        return OpenAiChatCompletionExecution.Failed(
                            "The runtime session cannot accept verifier results.");
                    }

                    var addedResults = await verificationSession.AddAcceptanceCriterionVerificationResultsAsync(
                        claims,
                        cancellationToken);
                    if (!addedResults.IsSuccess)
                    {
                        return OpenAiChatCompletionExecution.Failed(
                            addedResults.Error ?? "Verifier results could not be associated with the active criteria.");
                    }
                }
            }

            if (descriptor.ObservationBindings.IsDefaultOrEmpty ||
                !ToolObservationEvidenceParser.TryCreateBound(
                    observation,
                    descriptor,
                    out var semanticEvidence))
            {
                continue;
            }

            await evidenceSession.AddToolObservationEvidenceAsync(
                semanticEvidence,
                cancellationToken);
        }

        var acceptanceCriteriaEvaluation =
            (await session.GetStatusAsync(cancellationToken)).AcceptanceCriteriaEvaluation;
        if (acceptanceCriteriaEvaluation is not null)
        {
            acceptanceCriteriaEvaluation = AcceptanceCriterionVerificationPlanProjector.Project(
                acceptanceCriteriaEvaluation,
                tools.GetDescriptors());
        }

        return new OpenAiChatCompletionExecution(
            lastTurn,
            acceptanceCriteriaEvaluation,
            completedToolReasoning,
            completedToolContent,
            null);
    }

    private static ImmutableArray<AcceptanceCriterion> GetActiveCriteria(
        LatticeAcceptanceCriteriaEvaluation? evaluation)
    {
        if (evaluation is null || evaluation.Criteria.IsDefaultOrEmpty)
        {
            return ImmutableArray<AcceptanceCriterion>.Empty;
        }

        var criteria = ImmutableArray.CreateBuilder<AcceptanceCriterion>();
        foreach (var item in evaluation.Criteria)
        {
            if (!AcceptanceCriterionKindParser.TryParse(item.Kind, out var kind))
            {
                return ImmutableArray<AcceptanceCriterion>.Empty;
            }

            criteria.Add(new AcceptanceCriterion(item.Id, item.Description, item.IsRequired, kind));
        }

        return criteria.ToImmutable();
    }
}
