using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Intelligence;
using Lattice.Core.Tools;
using Lattice.Core.Verification;
using Lattice.Runtime;

namespace Lattice.Server;

internal static class OpenAiCompletionFormatter
{
    internal static string FormatToolContinuationTrace(
        IReadOnlyList<string> consumedFunctionNames,
        IReadOnlyList<OpenAiFunctionToolCall> nextToolCalls)
    {
        var consumed = string.Join(
            ", ",
            consumedFunctionNames.Distinct(StringComparer.OrdinalIgnoreCase));
        var next = string.Join(
            ", ",
            nextToolCalls.Select(call => call.Function.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase));

        return $"Consumed result(s) from manifest function(s): {consumed}. Resolved the next step to manifest function(s): {next}.";
    }

    internal static string FormatConsumedToolResultTrace(
        IReadOnlyList<string> consumedFunctionNames)
    {
        var names = string.Join(
            ", ",
            consumedFunctionNames.Distinct(StringComparer.OrdinalIgnoreCase));

        return $"Consumed result(s) from manifest function(s): {names}.";
    }

    internal static string FormatToolCallTrace(IReadOnlyList<OpenAiFunctionToolCall> toolCalls)
    {
        var names = toolCalls
            .Select(call => call.Function.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase);

        return $"Resolved the request to manifest function(s): {string.Join(", ", names)}.";
    }

    internal static string FormatExecutionTrace(LatticeTurnResult? turn)
    {
        if (turn is null || !turn.IsSuccess)
        {
            return string.Empty;
        }

        var entries = turn.Utterances
            .Select(FormatExecutionTraceEntry)
            .Where(entry => !string.IsNullOrWhiteSpace(entry));

        return string.Join(Environment.NewLine, entries);
    }

    private static string FormatExecutionTraceEntry(LatticeUtteranceResult utterance)
    {
        return utterance.Kind switch
        {
            LatticeUtteranceResultKind.StatementStored =>
                $"Stored {(utterance.EntryKind ?? LatticeKnowledgeEntryKind.Fact).ToString().ToLowerInvariant()}: {utterance.Meaning}",
            LatticeUtteranceResultKind.QuestionAnswered =>
                $"Evaluated the question against available evidence (supporting: {CountEvidence(utterance.SupportingEvidence)}, opposing: {CountEvidence(utterance.OpposingEvidence)}).",
            LatticeUtteranceResultKind.TaskCompleted =>
                "Matched and completed a supported task.",
            LatticeUtteranceResultKind.ObjectiveReceived or
            LatticeUtteranceResultKind.ObjectiveInformationReceived =>
                "Updated the active objective.",
            LatticeUtteranceResultKind.ClarificationRequired =>
                "A clarification is required before proceeding.",
            LatticeUtteranceResultKind.InformationUnavailable =>
                "No usable information was available for the request.",
            LatticeUtteranceResultKind.StatementRejected =>
                "The statement was rejected and was not stored.",
            LatticeUtteranceResultKind.UnsupportedQuestion =>
                "The question form is not currently supported.",
            _ => string.Empty
        };
    }

    private static int CountEvidence(System.Collections.Immutable.ImmutableArray<LatticeEvidence> evidence) =>
        evidence.IsDefault ? 0 : evidence.Length;

    internal static string FormatResponse(LatticeTurnResult? turn)
    {
        if (turn is null)
        {
            return "I couldn't process an empty conversation.";
        }

        if (!turn.IsSuccess)
        {
            return turn.Error ?? "The input could not be processed.";
        }

        var hasQuestionAnswer = turn.Utterances.Any(utterance =>
            utterance.Kind == LatticeUtteranceResultKind.QuestionAnswered);

        var messages = turn.Utterances
            .Where(utterance =>
                !hasQuestionAnswer ||
                utterance.Kind != LatticeUtteranceResultKind.StatementStored)
            .Select(FormatUtterance)
            .Where(message => !string.IsNullOrWhiteSpace(message));

        return string.Join(Environment.NewLine, messages);
    }

    private static string FormatUtterance(LatticeUtteranceResult utterance)
    {
        return utterance.Kind switch
        {
            LatticeUtteranceResultKind.StatementStored =>
                $"Stored {(utterance.EntryKind ?? LatticeKnowledgeEntryKind.Fact).ToString().ToLowerInvariant()}: {utterance.Meaning}",
            LatticeUtteranceResultKind.QuestionAnswered => FormatAnswer(utterance),
            LatticeUtteranceResultKind.TaskCompleted =>
                utterance.Message ?? string.Empty,
            LatticeUtteranceResultKind.ObjectiveReceived or
            LatticeUtteranceResultKind.ObjectiveInformationReceived =>
                utterance.Message ?? "Objective updated.",
            LatticeUtteranceResultKind.ClarificationRequired =>
                utterance.Message ?? "Please clarify.",
            LatticeUtteranceResultKind.InformationUnavailable or
            LatticeUtteranceResultKind.StatementRejected or
            LatticeUtteranceResultKind.UnsupportedQuestion =>
                utterance.Message ?? "The request could not be processed.",
            _ => utterance.Message ?? utterance.Meaning ?? string.Empty
        };
    }

    private static string FormatAnswer(LatticeUtteranceResult utterance)
    {
        return utterance.TruthValue switch
        {
            LatticeTruthValue.True => "Yes.",
            LatticeTruthValue.False => "No.",
            LatticeTruthValue.Both =>
                "There is contradictory evidence: both the statement and its negation are supported.",
            _ => "Unknown."
        };
    }
}
