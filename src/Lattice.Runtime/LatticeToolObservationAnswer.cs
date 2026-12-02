using System.Collections.Immutable;
using Lattice.Core.Tools;

namespace Lattice.Runtime;

/// <summary>
/// Describes the outcome of an exact, evidence-only tool observation query.
/// </summary>
public enum LatticeToolObservationAnswerStatus
{
    Answered,
    Ambiguous,
    Unavailable
}

/// <summary>
/// An answer derived only from fresh, explicitly mapped external observations.
/// Evidence retains the original tool and source provenance.
/// </summary>
public sealed record LatticeToolObservationAnswer(
    LatticeToolObservationAnswerStatus Status,
    string Subject,
    string AttributeName,
    object? Value,
    ImmutableArray<ToolObservationSemanticEvidence> Evidence);
