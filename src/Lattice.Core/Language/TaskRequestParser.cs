using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Lattice.Core.Generation;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class TaskRequestParser
{
    internal static bool TryParse(
        string source,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        if (CompositionalTaskParser.TryParse(source, sourceText, out utterance))
        {
            return true;
        }

        if (TaskCodeRequestPatterns.TryParseScriptCreationRequest(source, sourceText, out utterance))
        {
            return true;
        }

        if (TaskExploreRequestPatterns.TryParseHobbyExploration(source, sourceText, out utterance))
        {
            return true;
        }

        if (TaskExploreRequestPatterns.TryParseBrainstormUses(source, sourceText, out utterance))
        {
            return true;
        } 

        if (TaskExplainRequestPatterns.TryParseConceptExplanation(source, sourceText, out utterance))
        {
            return true;
        }

        if (TaskExplainRequestPatterns.TryParseOperationExplanation(source, sourceText, out utterance))
        {
            return true;
        } 

        if (TaskPlanRequestPatterns.TryParseLearningPath(source, sourceText, out utterance))
        {
            return true;
        }

        if (TaskPlanRequestPatterns.TryParseRoadTripPlan(source, sourceText, out utterance))
        {
            return true;
        }

        if (TaskWriteRequestPatterns.TryParseWritingRequest(source, sourceText, out utterance))
        {
            return true;
        }

        return TaskRecommendRequestPatterns.TryParseRecommendationRequest(source, sourceText, out utterance);
    }
}
