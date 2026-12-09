using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Lattice.Core.Generation;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class TaskExplainRequestPatterns
{
    private static readonly Regex ConceptExplanationPattern = new(
        @"^\s*(?:Can|Could) you explain (?<topic>.+?)(?:\s+in\s+(?<context>.+?))?(?:\s+in simple terms)?(?:\s+for someone new to (?:the field of )?.+?)?\??\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex OperationExplanationPattern = new(
        @"^\s*How do you operate (?:a|an|the) (?<vehicle>car|vehicle) with (?:a|an|the) (?<transmission>[A-Za-z][A-Za-z -]*?)\??\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool TryParseConceptExplanation(
        string source,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;
        var match = ConceptExplanationPattern.Match(source);

        if (!match.Success)
        {
            return false;
        }

        var subject = string.Join(
            '-',
            match.Groups["topic"].Value.Trim()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToLowerInvariant();
        if (subject.Length == 0)
        {
            return false;
        }

        var context = match.Groups["context"].Success
            ? match.Groups["context"].Value.Trim()
            : null;
        var formula = new TaskRequestFormula(
            TaskRequestAction.Explain,
            subject,
            context,
            "conceptual-overview",
            null,
            ImmutableArray.Create("beginner-friendly"));

        utterance = new SemanticUtterance(
            UtteranceKind.TaskRequest,
            formula,
            sourceText.Trim());
        return true;
    }
    internal static bool TryParseOperationExplanation(
        string source,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;
        var match = OperationExplanationPattern.Match(source);

        if (!match.Success)
        {
            return false;
        }

        var transmission = string.Join(
            '-',
            match.Groups["transmission"].Value.Trim()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToLowerInvariant();
        var formula = new TaskRequestFormula(
            TaskRequestAction.Explain,
            transmission,
            match.Groups["vehicle"].Value.ToLowerInvariant(),
            "procedure",
            null,
            ImmutableArray.Create("operating-procedure"));

        utterance = new SemanticUtterance(
            UtteranceKind.TaskRequest,
            formula,
            sourceText.Trim());
        return true;
    }
}
