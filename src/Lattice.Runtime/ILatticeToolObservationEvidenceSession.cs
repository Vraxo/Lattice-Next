using System.Collections.Immutable;
using Lattice.Core.Tools;

namespace Lattice.Runtime;

/// <summary>
/// Optional runtime capability for retaining and retrieving explicitly mapped tool observations.
/// Returned values remain external evidence, not trusted knowledge or reasoning premises.
/// </summary>
public interface ILatticeToolObservationEvidenceSession
{
    ValueTask AddToolObservationEvidenceAsync(
        ImmutableArray<ToolObservationSemanticEvidence> evidence,
        CancellationToken cancellationToken = default);

    ValueTask<ImmutableArray<ToolObservationSemanticEvidence>> GetToolObservationEvidenceAsync(
        string subject,
        string attributeName,
        CancellationToken cancellationToken = default);

    ValueTask<LatticeToolObservationAnswer> AnswerToolObservationQuestionAsync(
        string subject,
        string attributeName,
        CancellationToken cancellationToken = default);
}
