using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Verification;

namespace Lattice.Runtime;

/// <summary>Accepts verifier claims already validated against tool-manifest coverage declarations.</summary>
public interface ILatticeAcceptanceCriterionVerificationSession
{
    ValueTask<LatticeAcceptanceCriteriaResult> AddAcceptanceCriterionVerificationResultsAsync(
        ImmutableArray<AcceptanceCriterionVerificationResult> results,
        CancellationToken cancellationToken = default);
}
