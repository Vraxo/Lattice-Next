using System.Collections.Immutable;
using Lattice.Core.Tools;

namespace Lattice.Runtime;

/// <summary>
/// Optional runtime capability for sessions that can review explicitly mapped tool observations.
/// </summary>
public interface ILatticeToolObservationEvidenceSession
{
    ValueTask AddToolObservationEvidenceAsync(
        ImmutableArray<ToolObservationSemanticEvidence> evidence,
        CancellationToken cancellationToken = default);
}
