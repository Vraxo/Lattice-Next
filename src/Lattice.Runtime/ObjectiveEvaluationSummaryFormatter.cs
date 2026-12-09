using System.Globalization;
using System.Text;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

internal static class ObjectiveEvaluationSummaryFormatter
{
        internal static void AppendDecisionSummary(
            StringBuilder output,
            ObjectiveEvaluation evaluation) =>
            ObjectiveDecisionSummaryWriter.AppendDecisionSummary(output, evaluation);

        internal static void AppendPlanSummary(StringBuilder output, ObjectiveEvaluation evaluation) =>
            ObjectivePlanSummaryWriter.AppendPlanSummary(output, evaluation);

        internal static void AppendShortlistedOptions(
            StringBuilder output,
            ObjectiveRecommendation recommendation,
            IReadOnlyList<CandidateAssessment> candidates) =>
            ObjectiveShortlistSectionWriter.AppendShortlistedOptions(output, recommendation, candidates);

        internal static void AppendRecommendation(
            StringBuilder output,
            ObjectiveRecommendation recommendation,
            IReadOnlyList<CandidateAssessment> candidates) =>
            ObjectiveRecommendationSummaryWriter.AppendRecommendation(output, recommendation, candidates);
}
