using System.Collections.Immutable;
using Lattice.Core.Tools;

namespace Lattice.Runtime;

internal static class LatticeToolObservationQuestionAnswerer
{
    public static LatticeToolObservationAnswer Answer(
        string subject,
        string attributeName,
        ImmutableArray<ToolObservationSemanticEvidence> evidence)
    {
        if (evidence.IsDefaultOrEmpty)
        {
            return new LatticeToolObservationAnswer(
                LatticeToolObservationAnswerStatus.Unavailable,
                subject,
                attributeName,
                null,
                ImmutableArray<ToolObservationSemanticEvidence>.Empty);
        }

        var distinctValues = evidence
            .Select(item => item.Value)
            .Distinct()
            .Take(2)
            .ToArray();

        return distinctValues.Length switch
        {
            1 => new LatticeToolObservationAnswer(
                LatticeToolObservationAnswerStatus.Answered,
                subject,
                attributeName,
                distinctValues[0],
                evidence),
            _ => new LatticeToolObservationAnswer(
                LatticeToolObservationAnswerStatus.Ambiguous,
                subject,
                attributeName,
                null,
                evidence)
        };
    }
}
