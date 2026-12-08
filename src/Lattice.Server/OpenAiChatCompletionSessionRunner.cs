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
        var verifierResults = ImmutableArray<AcceptanceCriterionVerificationResult>.Empty;
        var verificationCriteria = request.Lattice is null || request.Lattice.Criteria.IsDefaultOrEmpty
            ? ImmutableArray<AcceptanceCriterion>.Empty
            : request.Lattice.Criteria
                .Select(item =>
                {
                    if (!AcceptanceCriterionKindParser.TryParse(item.Kind, out var kind))
                    {
                        return null;
                    }

                    return new AcceptanceCriterion(item.Id, item.Description, item.IsRequired, kind);
                })
                .Where(item => item is not null)
                .Select(item => item!)
                .ToImmutableArray();

        await using var session = await sessions.CreateAsync(cancellationToken);
        LatticeTurnResult? lastTurn = null;
        var latestUserIndex = messages.FindLastIndex(message =>
            string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(message.GetText()));

        if (continuedToolCall is not null)
        {
            var configured = await session.SetAcceptanceCriteriaAsync(
                request.Lattice!,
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
                (messageIndex <= latestUserIndex ||
                 !string.Equals(message.Role, "tool", StringComparison.OrdinalIgnoreCase)))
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
                    break;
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
                request.Lattice is not null &&
                !descriptor.VerificationCapabilities.IsDefaultOrEmpty)
            {
                var observedAtUtc = DateTimeOffset.UtcNow;
                if (AcceptanceCriterionVerificationResultParser.TryCreate(
                        observation,
                        descriptor,
                        verificationCriteria,
                        observedAtUtc,
                        DateTimeOffset.UtcNow,
                        out var claims))
                {
                    if (!AcceptanceCriterionVerificationResultParser.TryCombine(
                            verifierResults,
                            claims,
                            out var combined))
                    {
                        return OpenAiChatCompletionExecution.Failed(
                            "Tool results contain duplicate or conflicting verifier claims.");
                    }

                    verifierResults = combined;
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

        if (!verifierResults.IsDefaultOrEmpty)
        {
            if (session is not ILatticeAcceptanceCriterionVerificationSession verificationSession)
            {
                return OpenAiChatCompletionExecution.Failed(
                    "The runtime session cannot accept verifier results.");
            }

            var addedResults = await verificationSession.AddAcceptanceCriterionVerificationResultsAsync(
                verifierResults,
                cancellationToken);
            if (!addedResults.IsSuccess)
            {
                return OpenAiChatCompletionExecution.Failed(
                    addedResults.Error ?? "Verifier results could not be associated with the active criteria.");
            }
        }

        var acceptanceCriteriaEvaluation = request.Lattice is null
            ? null
            : (await session.GetStatusAsync(cancellationToken)).AcceptanceCriteriaEvaluation;
        return new OpenAiChatCompletionExecution(
            lastTurn,
            acceptanceCriteriaEvaluation,
            completedToolReasoning,
            completedToolContent,
            null);
    }
}
