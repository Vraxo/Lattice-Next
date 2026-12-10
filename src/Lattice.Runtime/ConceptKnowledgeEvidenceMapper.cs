using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Reasoning;


namespace Lattice.Runtime;

internal static class ConceptKnowledgeEvidenceMapper
{
    internal static LatticeEvidence MapEvidence(ProofNode proof)
    {
        var premises = ImmutableArray.CreateBuilder<LatticeEvidence>();

        if (proof.Premise is not null)
        {
            premises.Add(MapEvidence(proof.Premise));
        }

        if (!proof.AdditionalPremises.IsDefaultOrEmpty)
        {
            foreach (var premise in proof.AdditionalPremises)
            {
                premises.Add(MapEvidence(premise));
            }
        }

        return new LatticeEvidence(
            proof.Kind == ProofNodeKind.Asserted
                ? LatticeEvidenceKind.Asserted
                : LatticeEvidenceKind.Derived,
            proof.Polarity == EvidencePolarity.Positive
                ? LatticeEvidencePolarity.Positive
                : LatticeEvidencePolarity.Negative,
            MapSources(proof.Sources),
            premises.ToImmutable());
    }

    internal static LatticeEvidence MapRuleEvidence(UniversalRule rule) =>
        new(
            LatticeEvidenceKind.Asserted,
            rule.ConclusionPolarity == EvidencePolarity.Positive
                ? LatticeEvidencePolarity.Positive
                : LatticeEvidencePolarity.Negative,
            MapSources(rule.Sources),
            ImmutableArray<LatticeEvidence>.Empty);

    private static ImmutableArray<LatticeEvidenceSource> MapSources(
        ImmutableArray<KnowledgeSource> sources) =>
        sources
            .Select(source => new LatticeEvidenceSource(
                source.Kind switch
                {
                    KnowledgeSourceKind.UserAssertion => LatticeKnowledgeSourceKind.UserAssertion,
                    KnowledgeSourceKind.ImportedClaim => LatticeKnowledgeSourceKind.ImportedClaim,
                    KnowledgeSourceKind.ExternalObservation => LatticeKnowledgeSourceKind.ExternalObservation,
                    _ => throw new ArgumentOutOfRangeException(nameof(source), source.Kind, "Unsupported knowledge source kind.")
                },
                source.SourceText,
                source.SourceId,
                source.ResolvedReferent?.Value))
            .ToImmutableArray();

    internal static string GetEvidenceKey(LatticeEvidence evidence) =>
        $"{evidence.Kind}:{evidence.Polarity}:{string.Join(";", evidence.Sources.Select(source => $"{source.Kind}:{source.SourceId}:{source.SourceText}"))}";

    internal static string GetFactKey(ProofNode proof) =>
        $"{proof.Predicate.Predicate.Value}:{string.Join("|", proof.Predicate.Arguments)}:{proof.Polarity}";
}
