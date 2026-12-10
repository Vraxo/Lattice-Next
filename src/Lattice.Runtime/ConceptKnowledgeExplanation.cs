using System.Collections.Immutable;
using Lattice.Client;

namespace Lattice.Runtime;

internal sealed record ConceptKnowledgeExplanation(
    string Message,
    ImmutableArray<LatticeEvidence> Evidence);
