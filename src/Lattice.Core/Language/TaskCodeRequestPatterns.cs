using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Lattice.Core.Generation;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class TaskCodeRequestPatterns
{
    private static readonly Regex ScriptCreationPattern = new(
        @"^\s*How would I create a script for (?<application>[A-Za-z][A-Za-z0-9 -]*?) that (?<task>.+?)\??\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool TryParseScriptCreationRequest(
        string source,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;
        var match = ScriptCreationPattern.Match(source);

        if (!match.Success)
        {
            return false;
        }

        var task = match.Groups["task"].Value.Trim().TrimEnd('?', '.', '!');
        var application = match.Groups["application"].Value.Trim();
        if (task.Length == 0 || application.Length == 0)
        {
            return false;
        }

        var formula = new TaskRequestFormula(
            TaskRequestAction.Code,
            SemanticWorldModel.Normalize(task),
            SemanticWorldModel.Normalize(application),
            "source-code",
            "program-generation",
            ImmutableArray.Create("source-code"))
        {
            Phrase = task
        };

        utterance = new SemanticUtterance(
            UtteranceKind.TaskRequest,
            formula,
            sourceText.Trim());
        return true;
    }
}
