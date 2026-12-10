using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Reasoning;

public sealed class ReasoningEngine
{
    public ImmutableArray<ProofNode> GetKnownFacts(KnowledgeBase knowledgeBase)
    {
        ArgumentNullException.ThrowIfNull(knowledgeBase);

        var proofs = new List<ProofNode>();

        foreach (var proof in FactDeriver.DeriveUnaryFacts(knowledgeBase)
            .Concat(FactDeriver.DeriveNegativeUnaryFacts(knowledgeBase))
            .Concat(knowledgeBase.Facts
                .Where(fact => fact.Predicate.Arguments.Length == 2)
                .Select(ProofOperations.CreateAssertedProof))
            .Concat(FactDeriver.DeriveRelationalFacts(knowledgeBase, EvidencePolarity.Positive))
            .Concat(FactDeriver.DeriveRelationalFacts(knowledgeBase, EvidencePolarity.Negative))
            .Concat(FactDeriver.DeriveExistentialFacts(knowledgeBase)))
        {
            ProofOperations.AddUniqueProof(proofs, proof);
        }

        return proofs.ToImmutableArray();
    }

    public ReasoningResult Ask(
        KnowledgeBase knowledgeBase,
        PredicateApplication query)
    {
        ArgumentNullException.ThrowIfNull(knowledgeBase);
        ArgumentNullException.ThrowIfNull(query);

        if (!TryGroundQuery(query, out var groundedQuery))
        {
            return new ReasoningResult(null);
        }

        query = groundedQuery;

        IEnumerable<ProofNode> positiveProofs;

        if (query.Arguments.Length == 2)
        {
            positiveProofs = knowledgeBase.Facts
                .Where(fact =>
                    fact.Polarity == EvidencePolarity.Positive &&
                    ProofOperations.IsSameGroundPredicate(fact.Predicate, query))
                .Select(ProofOperations.CreateAssertedProof)
                .Concat(FactDeriver.DeriveRelationalFacts(knowledgeBase, EvidencePolarity.Positive).Where(candidate =>
                    ProofOperations.IsSameGroundPredicate(candidate.Predicate, query)))
                .Concat(FactDeriver.DeriveExistentialFacts(knowledgeBase).Where(candidate =>
                    ProofOperations.IsSameGroundPredicate(candidate.Predicate, query)));
        }
        else if (query.Arguments.Length == 1 &&
            ProofOperations.TryGetFactKey(query, out var queryKey))
        {
            positiveProofs = FactDeriver.DeriveUnaryFacts(knowledgeBase)
                .Concat(FactDeriver.DeriveExistentialFacts(knowledgeBase))
                .Where(candidate =>
                    ProofOperations.TryGetFactKey(candidate.Predicate, out var key) &&
                    key == queryKey);
        }
        else
        {
            positiveProofs = knowledgeBase.Facts
                .Where(fact =>
                    fact.Polarity == EvidencePolarity.Positive &&
                    ProofOperations.IsSameGroundPredicate(fact.Predicate, query))
                .Select(ProofOperations.CreateAssertedProof);
        }

        var negativeDerivedProofs = query.Arguments.Length switch
        {
            1 => FactDeriver.DeriveNegativeUnaryFacts(knowledgeBase),
            2 => FactDeriver.DeriveRelationalFacts(knowledgeBase, EvidencePolarity.Negative),
            _ => []
        };
        var negativeProofs = knowledgeBase.Facts
            .Where(fact =>
                fact.Polarity == EvidencePolarity.Negative &&
                ProofOperations.IsSameGroundPredicate(fact.Predicate, query))
            .Select(ProofOperations.CreateAssertedProof)
            .Concat(negativeDerivedProofs.Where(candidate =>
                ProofOperations.IsSameGroundPredicate(candidate.Predicate, query)));

        return ProofOperations.CreateResult(positiveProofs, negativeProofs);
    }

    public ReasoningResult AskRelated(
        KnowledgeBase knowledgeBase,
        SemanticIdentifier relation,
        SemanticTerm subject)
    {
        ArgumentNullException.ThrowIfNull(knowledgeBase);

        if (string.IsNullOrWhiteSpace(relation.Value) ||
            subject is not (IndividualTerm or AnonymousIndividualTerm))
        {
            return new ReasoningResult(null);
        }

        var positiveProofs = knowledgeBase.Facts
            .Where(fact =>
                fact.Polarity == EvidencePolarity.Positive &&
                IsRelationForSubject(fact.Predicate, relation, subject))
            .Select(ProofOperations.CreateAssertedProof)
            .Concat(FactDeriver.DeriveRelationalFacts(
                knowledgeBase,
                EvidencePolarity.Positive)
                .Where(proof => IsRelationForSubject(proof.Predicate, relation, subject)))
            .Concat(FactDeriver.DeriveExistentialFacts(knowledgeBase)
                .Where(proof => IsRelationForSubject(proof.Predicate, relation, subject)));

        var negativeProofs = knowledgeBase.Facts
            .Where(fact =>
                fact.Polarity == EvidencePolarity.Negative &&
                IsRelationForSubject(fact.Predicate, relation, subject))
            .Select(ProofOperations.CreateAssertedProof)
            .Concat(FactDeriver.DeriveRelationalFacts(
                knowledgeBase,
                EvidencePolarity.Negative)
                .Where(proof => IsRelationForSubject(proof.Predicate, relation, subject)));

        return ProofOperations.CreateResult(positiveProofs, negativeProofs);
    }

    private static bool IsRelationForSubject(
        PredicateApplication predicate,
        SemanticIdentifier relation,
        SemanticTerm subject) =>
        predicate.Predicate == relation &&
        !predicate.Arguments.IsDefault &&
        predicate.Arguments.Length == 2 &&
        predicate.Arguments[0] == subject;

    public ReasoningResult Ask(
        KnowledgeBase knowledgeBase,
        UniversalQuantification query) =>
        UniversalRuleReasoner.Ask(knowledgeBase, query);

    public ReasoningResult Ask(
        KnowledgeBase knowledgeBase,
        Negation query)
    {
        ArgumentNullException.ThrowIfNull(knowledgeBase);
        ArgumentNullException.ThrowIfNull(query);

        if (query.Formula is not PredicateApplication predicate)
        {
            return new ReasoningResult(null);
        }

        var result = Ask(knowledgeBase, predicate);

        return ProofOperations.CreateResult(
            result.ContradictingProofs,
            result.Proofs);
    }

    public ReasoningResult Ask(
        KnowledgeBase knowledgeBase,
        ExistentialQuantification query) =>
        ExistentialQueryEvaluator.Ask(knowledgeBase, query);

    private static bool TryGroundQuery(
        PredicateApplication predicate,
        out PredicateApplication groundedPredicate)
    {
        groundedPredicate = predicate;

        if (string.IsNullOrWhiteSpace(predicate.Predicate.Value) ||
            predicate.Arguments.IsDefaultOrEmpty)
        {
            return false;
        }

        var arguments = ImmutableArray.CreateBuilder<SemanticTerm>(predicate.Arguments.Length);

        foreach (var argument in predicate.Arguments)
        {
            switch (argument)
            {
                case IndividualTerm individual when
                    !string.IsNullOrWhiteSpace(individual.Identifier.Value):
                    arguments.Add(individual);
                    break;

                case AnonymousIndividualTerm anonymous when
                    !string.IsNullOrWhiteSpace(anonymous.Identity.Value):
                    arguments.Add(anonymous);
                    break;

                case DescriptiveIndividualTerm description
                    when !string.IsNullOrWhiteSpace(description.Head.Value) &&
                         !description.Modifiers.IsDefault &&
                         description.Modifiers.All(modifier =>
                             !string.IsNullOrWhiteSpace(modifier.Value)):
                    arguments.Add(new IndividualTerm(description.Identifier));
                    break;

                default:
                    return false;
            }
        }

        groundedPredicate = predicate with
        {
            Arguments = arguments.ToImmutable()
        };

        return true;
    }


}
